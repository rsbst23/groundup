using FluentAssertions;
using GroundUp.Core.Abstractions;
using GroundUp.Core.Dtos.Settings;
using GroundUp.Core.Enums;
using GroundUp.Core.Models;
using GroundUp.Core.Scopes;
using GroundUp.Data.Postgres;
using GroundUp.Events;
using GroundUp.Repositories.Settings;
using GroundUp.Tests.Host.Teams;
using GroundUp.Services.Settings;
using GroundUp.Auth.Data.Postgres.Scopes;
using GroundUp.Services.Scopes;
using GroundUp.Tests.Integration.Auth.QueryCounts;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;

namespace GroundUp.Tests.Integration.Scopes;

/// <summary>
/// GU-91 design §3: a setting's values for a whole chain are one query, so reading a key, or a list
/// page, costs the same at depth 7 (a team, five tenants, System) as at depth 2. On Postgres,
/// counted, not timed.
/// </summary>
[Collection("ScopeHierarchy")]
public sealed class SettingsQueryCountTests : IAsyncLifetime
{
    private const string Key = "test.query-count";
    private const string OverridesKey = "test.query-count-overrides";
    private static readonly string[] OverriddenTeams = ["Case 05000", "Case 07000", "Case 09999"];
    private readonly ScopeHierarchyFixture _fixture;
    private IReadOnlyList<SettingScopeEntry> _deep = [];
    private IReadOnlyList<SettingScopeEntry> _shallow = [];
    private List<Guid> _overriddenTeamIds = [];

    public SettingsQueryCountTests(ScopeHierarchyFixture fixture)
    {
        _fixture = fixture;
    }

    public async Task InitializeAsync()
    {
        var system = await _fixture.LevelIdAsync(ScopeLevelKeys.System);
        var tenant = await _fixture.LevelIdAsync(ScopeLevelKeys.Tenant);
        var team = await _fixture.LevelIdAsync(TeamScopeHierarchy.Key);
        _deep = [new(team, _fixture.Team), .. _fixture.LeafChain.Select(id => new SettingScopeEntry(tenant, id)), new(system, ScopeIds.System)];
        _shallow = [new(tenant, _fixture.Top), new(system, ScopeIds.System)];

        await using var context = _fixture.CreateSampleContext();
        var service = CreateService(context);
        var ensured = await service.EnsureDefinitionAsync(new EnsureSettingDefinitionRequest(
            Key, SettingDataType.Int, "1", "Query count", null, null, "test.query-count", "Query count",
            [ScopeLevelKeys.System, ScopeLevelKeys.Tenant, TeamScopeHierarchy.Key]));
        ensured.Success.Should().BeTrue(ensured.Message);
        // Values at System and at the top tenant, so both chains resolve from the database
        (await service.SetAsync(Key, "2", system, null)).Success.Should().BeTrue();
        (await service.SetAsync(Key, "3", tenant, _fixture.Top)).Success.Should().BeTrue();

        // A key with values on three of Leaf's teams and on a team under another parent
        ensured = await service.EnsureDefinitionAsync(new EnsureSettingDefinitionRequest(
            OverridesKey, SettingDataType.Int, "1", "Overrides", null, null, "test.query-count", "Query count",
            [ScopeLevelKeys.System, ScopeLevelKeys.Tenant, TeamScopeHierarchy.Key]));
        ensured.Success.Should().BeTrue(ensured.Message);
        _overriddenTeamIds = context.Set<GroundUp.Tests.Host.Teams.Team>()
            .Where(t => t.TenantId == _fixture.Leaf && OverriddenTeams.Contains(t.Name))
            .Select(t => t.Id)
            .ToList();
        foreach (var id in _overriddenTeamIds.Append(_fixture.OrphanTeam))
        {
            (await service.SetAsync(OverridesKey, "5", team, id)).Success.Should().BeTrue();
        }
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

    [Fact]
    public async Task TreeChildren_PageOfTenThousandTeams_SameQueriesOnEveryPage()
    {
        var first = await CountTreeAsync(t => t.GetChildrenAsync(
            Key, ScopeLevelKeys.Tenant, _fixture.Leaf, TeamScopeHierarchy.Key, new FilterParams { PageNumber = 1, PageSize = 50 }, false));
        var later = await CountTreeAsync(t => t.GetChildrenAsync(
            Key, ScopeLevelKeys.Tenant, _fixture.Leaf, TeamScopeHierarchy.Key, new FilterParams { PageNumber = 50, PageSize = 100 }, false));

        first.Result.Success.Should().BeTrue(first.Result.Message);
        first.Result.Data!.TotalRecords.Should().Be(ScopeHierarchyFixture.TeamCount);
        first.Result.Data.Items.Should().HaveCount(50);
        first.Result.Data.Items[0].EffectiveValue.Should().Be("3", "inherited from the top tenant");
        later.Result.Data!.Items.Should().HaveCount(100);
        later.Count.Should().Be(first.Count, "the page size and number do not change the number of queries");
    }

    [Fact]
    public async Task TreeChildren_OverridesOnly_LeafsTeamsWithAValue_OneQueryMoreThanAPage()
    {
        var all = await CountTreeAsync(t => t.GetChildrenAsync(
            OverridesKey, ScopeLevelKeys.Tenant, _fixture.Leaf, TeamScopeHierarchy.Key, new FilterParams { PageSize = 50 }, false));
        var overrides = await CountTreeAsync(t => t.GetChildrenAsync(
            OverridesKey, ScopeLevelKeys.Tenant, _fixture.Leaf, TeamScopeHierarchy.Key, new FilterParams { PageSize = 50 }, true));

        overrides.Result.Success.Should().BeTrue(overrides.Result.Message);
        overrides.Result.Data!.TotalRecords.Should().Be(3, "the orphan team's value is under another parent");
        overrides.Result.Data.Items.Select(i => i.Name).Should().Equal(OverriddenTeams);
        overrides.Count.Should().Be(all.Count + 1, "the ids with a value, then the same page query, limited to them");
    }

    [Fact]
    public async Task TreeChildren_CannotSeeEveryChild_OnePageFromTheBrowser_LimitedToTheOverrides()
    {
        var authorizer = Substitute.For<ISettingsAuthorizer>();
        authorizer.CanReadAsync(Arg.Any<ScopeRef>(), Arg.Any<CancellationToken>()).Returns(true);
        var browser = Substitute.For<ISettingsScopeBrowser>();
        var filter = new FilterParams { PageNumber = 2, PageSize = 1, SearchTerm = "Case" };
        browser.ListMemberChildrenAsync(default, default!, default!, default!, default, default).ReturnsForAnyArgs(new PaginatedData<ScopeNodeInfo>
        {
            Items = [new ScopeNodeInfo(_overriddenTeamIds[1], "Case 07000", ScopeLevelKeys.Tenant, _fixture.Leaf)],
            PageNumber = 2,
            PageSize = 1,
            TotalRecords = 2
        });

        var result = await CountTreeAsync(
            t => t.GetChildrenAsync(OverridesKey, ScopeLevelKeys.Tenant, _fixture.Leaf, TeamScopeHierarchy.Key, filter, true),
            authorizer: authorizer,
            browser: browser);

        result.Result.Success.Should().BeTrue(result.Result.Message);
        result.Result.Data!.TotalRecords.Should().Be(2);
        result.Result.Data.Items.Should().ContainSingle(i => i.Name == "Case 07000" && i.Value == "5");
        await browser.Received(1).ListMemberChildrenAsync(
            Arg.Is<ScopeRef>(p => p.ScopeId == _fixture.Leaf),
            ScopeLevelKeys.Tenant,
            TeamScopeHierarchy.Key,
            filter,
            Arg.Is<IReadOnlyCollection<Guid>>(ids => ids.Count == 4 && _overriddenTeamIds.All(ids.Contains)),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task TreeChain_DepthSeven_FixedQueries()
    {
        var team = await _fixture.LevelIdAsync(TeamScopeHierarchy.Key);

        var chain = await CountTreeAsync(t => t.GetChainAsync(Key), new ScopeRef(team, _fixture.Team));

        chain.Result.Data!.Chain.Should().HaveCount(7);
        chain.Count.Should().BeLessThanOrEqualTo(8, "the definition, the chain's two hierarchy reads, the levels and one values query");
    }

    /// <summary>The tree service over Postgres, with the request in the top tenant (or <paramref name="requestScope"/>).</summary>
    private async Task<(int Count, T Result)> CountTreeAsync<T>(
        Func<SettingsTreeService, Task<T>> read,
        ScopeRef? requestScope = null,
        ISettingsAuthorizer? authorizer = null,
        ISettingsScopeBrowser? browser = null)
    {
        var counter = new CountingCommandInterceptor();
        await using var sample = _fixture.CreateSampleContext(counter);
        await using var auth = _fixture.CreateAuthContext(counter);
        IScopeHierarchy[] hierarchies =
        [
            new SystemScopeHierarchy(), new TenantScopeHierarchy(auth), new TeamScopeHierarchy(sample)
        ];
        var chains = new ScopeChainService(_fixture.Levels, hierarchies, new MemoryCache(new MemoryCacheOptions()), NullLogger<ScopeChainService>.Instance);
        var request = requestScope ?? new ScopeRef(await _fixture.LevelIdAsync(ScopeLevelKeys.Tenant), _fixture.Top);
        var tree = new SettingsTreeService(
            new SettingsRepository(sample, new PostgresUniqueConstraintDetector()),
            authorizer ?? new AllowAllSettingsAuthorizer(),
            new FixedCurrentScope(request),
            chains,
            _fixture.Levels,
            hierarchies,
            browser ?? new NoMemberChildrenBrowser());
        counter.Reset();
        var result = await read(tree);
        return (counter.Count, result);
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
