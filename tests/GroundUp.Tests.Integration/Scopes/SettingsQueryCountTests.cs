using FluentAssertions;
using GroundUp.Core.Abstractions;
using GroundUp.Core.Dtos.Settings;
using GroundUp.Core.Enums;
using GroundUp.Core.Models;
using GroundUp.Core.Scopes;
using GroundUp.Data.Postgres;
using GroundUp.Events;
using GroundUp.Repositories.Settings;
using GroundUp.Sample.Scopes;
using GroundUp.Services.Settings;
using GroundUp.Tests.Integration.Auth.QueryCounts;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;
using NSubstitute;

namespace GroundUp.Tests.Integration.Scopes;

/// <summary>
/// GU-91 design §3: a setting's values for a whole chain are one query, so reading a key, or a list
/// page, costs the same at depth 7 (a workspace, five tenants, System) as at depth 2. On Postgres,
/// counted, not timed.
/// </summary>
[Collection("ScopeHierarchy")]
public sealed class SettingsQueryCountTests : IAsyncLifetime
{
    private const string Key = "test.query-count";
    private readonly ScopeHierarchyFixture _fixture;
    private IReadOnlyList<SettingScopeEntry> _deep = [];
    private IReadOnlyList<SettingScopeEntry> _shallow = [];

    public SettingsQueryCountTests(ScopeHierarchyFixture fixture)
    {
        _fixture = fixture;
    }

    public async Task InitializeAsync()
    {
        var system = await _fixture.LevelIdAsync(ScopeLevelKeys.System);
        var tenant = await _fixture.LevelIdAsync(ScopeLevelKeys.Tenant);
        var workspace = await _fixture.LevelIdAsync(WorkspaceScopeHierarchy.Key);
        _deep = [new(workspace, _fixture.Workspace), .. _fixture.LeafChain.Select(id => new SettingScopeEntry(tenant, id)), new(system, ScopeIds.System)];
        _shallow = [new(tenant, _fixture.Top), new(system, ScopeIds.System)];

        await using var context = _fixture.CreateSampleContext();
        var service = CreateService(context);
        var ensured = await service.EnsureDefinitionAsync(new EnsureSettingDefinitionRequest(
            Key, SettingDataType.Int, "1", "Query count", null, null, "test.query-count", "Query count",
            [ScopeLevelKeys.System, ScopeLevelKeys.Tenant, WorkspaceScopeHierarchy.Key]));
        ensured.Success.Should().BeTrue(ensured.Message);
        // Values at System and at the top tenant, so both chains resolve from the database
        (await service.SetAsync(Key, "2", system, null)).Success.Should().BeTrue();
        (await service.SetAsync(Key, "3", tenant, _fixture.Top)).Success.Should().BeTrue();
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task GetAsync_DepthSeven_SameQueriesAsDepthTwo()
    {
        var shallow = await CountAsync(s => s.GetAsync<int>(Key, _shallow));
        var deep = await CountAsync(s => s.GetAsync<int>(Key, _deep));

        deep.Count.Should().Be(shallow.Count);
        deep.Count.Should().BeLessThanOrEqualTo(4, "the definition (with its levels and options) and one values query");
        deep.Result.Data.Should().Be(3, "the top tenant's value, five levels up");
    }

    [Fact]
    public async Task GetAllForScopeAsync_DepthSeven_SameQueriesAsDepthTwo()
    {
        var shallow = await CountAsync(s => s.GetAllForScopeAsync(_shallow));
        var deep = await CountAsync(s => s.GetAllForScopeAsync(_deep));

        deep.Count.Should().Be(shallow.Count);
        deep.Result.Data!.Single(r => r.Definition.Key == Key).EffectiveValue.Should().Be("3");
    }

    private async Task<(int Count, T Result)> CountAsync<T>(Func<SettingsService, Task<T>> read)
    {
        var counter = new CountingCommandInterceptor();
        await using var context = _fixture.CreateSampleContext(counter);
        var service = CreateService(context);
        counter.Reset();
        var result = await read(service);
        return (counter.Count, result);
    }

    // No cache, so every read reaches the database
    private static SettingsService CreateService(GroundUpDbContext context)
        => new(
            new SettingsRepository(context, new PostgresUniqueConstraintDetector()),
            Substitute.For<IEventBus>(),
            Substitute.For<IScopeChainProvider>(),
            new MemoryCache(new MemoryCacheOptions()),
            Options.Create(new SettingsCacheOptions { CacheDuration = TimeSpan.Zero }),
            new SettingsCacheKeyTracker(),
            new AllowAllSettingsAuthorizer());
}
