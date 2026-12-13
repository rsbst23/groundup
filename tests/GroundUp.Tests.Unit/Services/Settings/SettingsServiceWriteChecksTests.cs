using FluentAssertions;
using GroundUp.Core.Abstractions;
using GroundUp.Core.Entities.Settings;
using GroundUp.Core.Enums;
using GroundUp.Core.Models;
using GroundUp.Core.Scopes;
using GroundUp.Events;
using GroundUp.Repositories.Settings;
using GroundUp.Services.Settings;
using GroundUp.Tests.Unit.Repositories;
using GroundUp.Tests.Unit.Services.Settings.TestHelpers;
using Microsoft.EntityFrameworkCore;
using NSubstitute;

namespace GroundUp.Tests.Unit.Services.Settings;

/// <summary>
/// GU-91 task 2: an empty write clears the value, type checks, a scope its level does not know,
/// secrets masked in events, a row without a value treated as no value, hidden definitions left out
/// of lists, and a deleted scope's values removed.
/// </summary>
public sealed class SettingsServiceWriteChecksTests : IDisposable
{
    private readonly SettingsTestFixture _fixture = new();
    private readonly IScopeChainService _chains = Substitute.For<IScopeChainService>();

    public void Dispose() => _fixture.Dispose();

    private SettingsService CreateService(TestSettingsDbContext context)
        => new(
            new SettingsRepository(context, SqliteUniqueConstraintDetector.Instance),
            _fixture.EventBus,
            _fixture.ScopeChainProvider,
            _fixture.MemoryCache,
            _fixture.CacheOptions,
            _fixture.CacheKeyTracker,
            _fixture.Authorizer,
            chains: _chains);

    private void ScopeExists(Guid levelId, Guid scopeId)
        => _chains.GetChainAsync(new ScopeRef(levelId, scopeId), Arg.Any<CancellationToken>())
            .Returns(new ScopeChain([new ScopeNode(new ScopeRef(levelId, scopeId), "tenant", "Acme", null)]));

    private SettingChangedEvent? LastEvent()
        => _fixture.EventBus.ReceivedCalls()
            .Select(c => c.GetArguments().FirstOrDefault())
            .OfType<SettingChangedEvent>()
            .LastOrDefault();

    [Fact]
    public async Task SetAsync_EmptyValue_DeletesTheRowAndPublishesTheChange()
    {
        await using var context = _fixture.CreateContext();
        var system = await SettingsTestFixture.SeedLevelAsync(context, "System");
        var definition = await SettingsTestFixture.SeedDefinitionAsync(context, key: "Clear", allowedLevelIds: system);
        await SettingsTestFixture.SeedValueAsync(context, definition.Id, system, null, "old");

        var result = await CreateService(context).SetAsync("Clear", "  ", system, null);

        result.Success.Should().BeTrue(result.Message);
        result.Data.Should().BeNull();
        (await context.Set<SettingValue>().CountAsync()).Should().Be(0);
        LastEvent()!.OldValue.Should().Be("old");
        LastEvent()!.NewValue.Should().BeNull();
    }

    [Fact]
    public async Task SetAsync_EmptyValueAndNothingStored_SucceedsWithoutAnEvent()
    {
        await using var context = _fixture.CreateContext();
        var system = await SettingsTestFixture.SeedLevelAsync(context, "System");
        await SettingsTestFixture.SeedDefinitionAsync(context, key: "Nothing", allowedLevelIds: system);

        var result = await CreateService(context).SetAsync("Nothing", "", system, null);

        result.Success.Should().BeTrue();
        LastEvent().Should().BeNull();
    }

    [Fact]
    public async Task SetAsync_EmptyRequiredValueAtSystem_BadRequest()
    {
        await using var context = _fixture.CreateContext();
        var system = await SettingsTestFixture.SeedLevelAsync(context, "System");
        await SettingsTestFixture.SeedDefinitionAsync(context, key: "Required", isRequired: true, allowedLevelIds: system);

        var result = await CreateService(context).SetAsync("Required", "", system, null);

        result.StatusCode.Should().Be(400);
    }

    [Fact]
    public async Task SetAsync_EmptyRequiredValueBelowSystem_ClearsSoItInherits()
    {
        await using var context = _fixture.CreateContext();
        var system = await SettingsTestFixture.SeedLevelAsync(context, "System");
        var tenant = await SettingsTestFixture.SeedLevelAsync(context, "Tenant", 1);
        await SettingsTestFixture.SeedDefinitionAsync(context, key: "RequiredBelow", isRequired: true, allowedLevelIds: [system, tenant]);
        var tenantId = Guid.NewGuid();
        ScopeExists(tenant, tenantId);

        var result = await CreateService(context).SetAsync("RequiredBelow", "", tenant, tenantId);

        result.Success.Should().BeTrue(result.Message);
    }

    [Theory]
    [InlineData(SettingDataType.Int, "abc")]
    [InlineData(SettingDataType.Bool, "yes")]
    [InlineData(SettingDataType.Date, "12/31/2026")]
    [InlineData(SettingDataType.Json, "{not json")]
    public async Task SetAsync_ValueOfTheWrongType_BadRequestNamingTheSetting(SettingDataType dataType, string value)
    {
        await using var context = _fixture.CreateContext();
        var system = await SettingsTestFixture.SeedLevelAsync(context, "System");
        await SettingsTestFixture.SeedDefinitionAsync(context, key: "Typed", dataType: dataType, allowedLevelIds: system);

        var result = await CreateService(context).SetAsync("Typed", value, system, null);

        result.StatusCode.Should().Be(400);
        result.Message.Should().Contain("'Typed'");
        (await context.Set<SettingValue>().CountAsync()).Should().Be(0);
    }

    [Fact]
    public async Task SetAsync_ScopeTheLevelDoesNotKnow_BadRequest()
    {
        await using var context = _fixture.CreateContext();
        var system = await SettingsTestFixture.SeedLevelAsync(context, "System");
        var tenant = await SettingsTestFixture.SeedLevelAsync(context, "Tenant", 1);
        await SettingsTestFixture.SeedDefinitionAsync(context, key: "Scoped", allowedLevelIds: [system, tenant]);

        var result = await CreateService(context).SetAsync("Scoped", "x", tenant, Guid.NewGuid());

        result.StatusCode.Should().Be(400);
        (await context.Set<SettingValue>().CountAsync()).Should().Be(0);
    }

    [Fact]
    public async Task SetAsync_KnownScope_Stored()
    {
        await using var context = _fixture.CreateContext();
        var system = await SettingsTestFixture.SeedLevelAsync(context, "System");
        var tenant = await SettingsTestFixture.SeedLevelAsync(context, "Tenant", 1);
        await SettingsTestFixture.SeedDefinitionAsync(context, key: "Scoped", allowedLevelIds: [system, tenant]);
        var tenantId = Guid.NewGuid();
        ScopeExists(tenant, tenantId);

        var result = await CreateService(context).SetAsync("Scoped", "x", tenant, tenantId);

        result.Success.Should().BeTrue(result.Message);
    }

    [Fact]
    public async Task SetAndDelete_SecretSetting_EventsCarryTheMask()
    {
        await using var context = _fixture.CreateContext();
        var system = await SettingsTestFixture.SeedLevelAsync(context, "System");
        await SettingsTestFixture.SeedDefinitionAsync(context, key: "Secret", isSecret: true, allowedLevelIds: system);
        var service = CreateService(context);

        await service.SetAsync("Secret", "first", system, null);
        var written = await service.SetAsync("Secret", "second", system, null);
        LastEvent()!.OldValue.Should().Be("***REDACTED***");
        LastEvent()!.NewValue.Should().Be("***REDACTED***");

        await service.DeleteValueAsync(written.Data!.Id);
        LastEvent()!.OldValue.Should().Be("***REDACTED***");
        LastEvent()!.NewValue.Should().BeNull();
    }

    [Fact]
    public async Task GetAsync_RowWithoutAValue_InheritsTheValueAbove()
    {
        await using var context = _fixture.CreateContext();
        var system = await SettingsTestFixture.SeedLevelAsync(context, "System");
        var tenant = await SettingsTestFixture.SeedLevelAsync(context, "Tenant", 1);
        var definition = await SettingsTestFixture.SeedDefinitionAsync(context, key: "Legacy", defaultValue: "default", allowedLevelIds: [system, tenant]);
        var tenantId = Guid.NewGuid();
        await SettingsTestFixture.SeedValueAsync(context, definition.Id, system, null, "from system");
        await SettingsTestFixture.SeedValueAsync(context, definition.Id, tenant, tenantId, null);
        SettingScopeEntry[] chain = [new(tenant, tenantId), new(system, ScopeIds.System)];

        var single = await CreateService(context).GetAsync<string>("Legacy", chain);
        var list = await CreateService(context).GetAllForScopeAsync(chain);

        single.Data.Should().Be("from system");
        list.Data!.Single(r => r.Definition.Key == "Legacy").EffectiveValue.Should().Be("from system");
    }

    [Fact]
    public async Task GetAllForScopeAsync_HiddenDefinition_LeftOut()
    {
        await using var context = _fixture.CreateContext();
        var system = await SettingsTestFixture.SeedLevelAsync(context, "System");
        await SettingsTestFixture.SeedDefinitionAsync(context, key: "Shown", allowedLevelIds: system);
        var hidden = await SettingsTestFixture.SeedDefinitionAsync(context, key: "Hidden", allowedLevelIds: system);
        hidden.IsVisible = false;
        await context.SaveChangesAsync();

        var list = await CreateService(context).GetAllForScopeAsync([new SettingScopeEntry(system, ScopeIds.System)]);
        var byKey = await CreateService(context).GetAsync<string>("Hidden", [new SettingScopeEntry(system, ScopeIds.System)]);

        list.Data!.Select(r => r.Definition.Key).Should().Equal("Shown");
        byKey.Success.Should().BeTrue("a read by key still finds a hidden setting");
    }

    [Fact]
    public async Task DeleteValuesForScopeAsync_RemovesTheValuesAndPublishesAChangePerKey()
    {
        await using var context = _fixture.CreateContext();
        var system = await SettingsTestFixture.SeedLevelAsync(context, "System");
        var tenant = await SettingsTestFixture.SeedLevelAsync(context, "Tenant", 1);
        var first = await SettingsTestFixture.SeedDefinitionAsync(context, key: "First", allowedLevelIds: [system, tenant]);
        var second = await SettingsTestFixture.SeedDefinitionAsync(context, key: "Second", allowedLevelIds: [system, tenant]);
        var tenantId = Guid.NewGuid();
        await SettingsTestFixture.SeedValueAsync(context, first.Id, tenant, tenantId, "1");
        await SettingsTestFixture.SeedValueAsync(context, second.Id, tenant, tenantId, "2");

        var result = await CreateService(context).DeleteValuesForScopeAsync(new ScopeRef(tenant, tenantId));

        result.Success.Should().BeTrue();
        (await context.Set<SettingValue>().CountAsync()).Should().Be(0);
        _fixture.EventBus.ReceivedCalls().Select(c => c.GetArguments().FirstOrDefault()).OfType<SettingChangedEvent>()
            .Select(e => e.SettingKey).Should().BeEquivalentTo(["First", "Second"]);
    }
}
