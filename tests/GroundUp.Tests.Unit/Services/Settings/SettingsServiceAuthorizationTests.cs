using FluentAssertions;
using GroundUp.Core.Abstractions;
using GroundUp.Core.Entities.Settings;
using GroundUp.Core.Enums;
using GroundUp.Events;
using GroundUp.Repositories.Settings;
using GroundUp.Services.Settings;
using GroundUp.Tests.Unit.Repositories;
using GroundUp.Tests.Unit.Services.Settings.TestHelpers;
using Microsoft.EntityFrameworkCore;
using NSubstitute;

namespace GroundUp.Tests.Unit.Services.Settings;

public sealed class SettingsServiceAuthorizationTests : IDisposable
{
    private readonly SettingsTestFixture _fixture = new();
    private readonly ISettingsAuthorizer _authorizer = Substitute.For<ISettingsAuthorizer>();

    private SettingsService CreateService(TestSettingsDbContext context)
        => new(new SettingsRepository(context, SqliteUniqueConstraintDetector.Instance), _fixture.EventBus, _fixture.ScopeChainProvider, _fixture.MemoryCache,
            _fixture.CacheOptions, _fixture.CacheKeyTracker, _authorizer);

    private void Decide(SettingsAuthorizationResult result)
    {
        _authorizer.AuthorizeWriteAsync(default!, default, default, default, default)
            .ReturnsForAnyArgs(result);
        _authorizer.AuthorizeDeleteAsync(default!, default, default, default, default)
            .ReturnsForAnyArgs(result);
    }

    [Fact]
    public async Task SetAsync_Forbidden_ReturnsForbiddenAndWritesNothing()
    {
        using var context = _fixture.CreateContext();
        var levelId = await SettingsTestFixture.SeedLevelAsync(context, "System");
        await SettingsTestFixture.SeedDefinitionAsync(context, key: "Guarded", allowedLevelIds: levelId);
        Decide(SettingsAuthorizationResult.Forbidden);

        var result = await CreateService(context).SetAsync("Guarded", "value", levelId, null);

        result.Success.Should().BeFalse();
        result.StatusCode.Should().Be(403);
        (await context.Set<SettingValue>().CountAsync()).Should().Be(0);
        await _fixture.EventBus.DidNotReceiveWithAnyArgs().PublishAsync<SettingChangedEvent>(default!, default);
    }

    [Fact]
    public async Task SetAsync_Unauthenticated_Returns401()
    {
        using var context = _fixture.CreateContext();
        var levelId = await SettingsTestFixture.SeedLevelAsync(context, "System");
        await SettingsTestFixture.SeedDefinitionAsync(context, key: "Guarded", allowedLevelIds: levelId);
        Decide(SettingsAuthorizationResult.Unauthenticated);

        var result = await CreateService(context).SetAsync("Guarded", "value", levelId, null);

        result.StatusCode.Should().Be(401);
    }

    [Fact]
    public async Task SetAsync_Forbidden_UnknownKeyAlsoReturnsForbiddenNotNotFound()
    {
        using var context = _fixture.CreateContext();
        var levelId = await SettingsTestFixture.SeedLevelAsync(context, "System");
        Decide(SettingsAuthorizationResult.Forbidden);

        var result = await CreateService(context).SetAsync("does.not.exist", "value", levelId, null);

        result.StatusCode.Should().Be(403);
    }

    [Fact]
    public async Task SetAsync_Allowed_PassesKeyLevelKeyAndScopeToAuthorizer()
    {
        using var context = _fixture.CreateContext();
        var levelId = await SettingsTestFixture.SeedLevelAsync(context, "Tenant");
        await SettingsTestFixture.SeedDefinitionAsync(context, key: "Guarded", allowedLevelIds: levelId);
        var tenantId = Guid.NewGuid();
        Decide(SettingsAuthorizationResult.Allowed);

        var result = await CreateService(context).SetAsync("Guarded", "value", levelId, tenantId);

        result.Success.Should().BeTrue();
        await _authorizer.Received(1).AuthorizeWriteAsync("Guarded", levelId, "tenant", tenantId, Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task SetAsync_EmptyValue_ClearsSoItNeedsTheDeleteRightNotTheUpdateRight(string empty)
    {
        // An empty value clears the value (the web app's Clear button), so it is a delete (GU-118)
        using var context = _fixture.CreateContext();
        var levelId = await SettingsTestFixture.SeedLevelAsync(context, "Tenant");
        var definition = await SettingsTestFixture.SeedDefinitionAsync(context, key: "Guarded", allowedLevelIds: levelId);
        var tenantId = Guid.NewGuid();
        var valueId = await SettingsTestFixture.SeedValueAsync(context, definition.Id, levelId, tenantId, "keep");
        _authorizer.AuthorizeWriteAsync(default!, default, default, default, default).ReturnsForAnyArgs(SettingsAuthorizationResult.Allowed);
        _authorizer.AuthorizeDeleteAsync(default!, default, default, default, default).ReturnsForAnyArgs(SettingsAuthorizationResult.Forbidden);

        var result = await CreateService(context).SetAsync("Guarded", empty, levelId, tenantId);

        result.StatusCode.Should().Be(403, "holding only the update right must not allow clearing");
        await _authorizer.Received(1).AuthorizeDeleteAsync("Guarded", levelId, "tenant", tenantId, Arg.Any<CancellationToken>());
        await _authorizer.DidNotReceiveWithAnyArgs().AuthorizeWriteAsync(default!, default, default, default, default);
        (await context.Set<SettingValue>().AnyAsync(v => v.Id == valueId)).Should().BeTrue();
    }

    [Fact]
    public async Task SetAsync_EmptyValueWithTheDeleteRight_Clears()
    {
        using var context = _fixture.CreateContext();
        var levelId = await SettingsTestFixture.SeedLevelAsync(context, "Tenant");
        var definition = await SettingsTestFixture.SeedDefinitionAsync(context, key: "Guarded", allowedLevelIds: levelId);
        var tenantId = Guid.NewGuid();
        await SettingsTestFixture.SeedValueAsync(context, definition.Id, levelId, tenantId, "gone");
        _authorizer.AuthorizeWriteAsync(default!, default, default, default, default).ReturnsForAnyArgs(SettingsAuthorizationResult.Forbidden);
        _authorizer.AuthorizeDeleteAsync(default!, default, default, default, default).ReturnsForAnyArgs(SettingsAuthorizationResult.Allowed);

        var result = await CreateService(context).SetAsync("Guarded", "", levelId, tenantId);

        result.Success.Should().BeTrue(result.Message);
        (await context.Set<SettingValue>().CountAsync()).Should().Be(0);
    }

    [Fact]
    public async Task SetAsync_NonEmptyValue_StillNeedsTheUpdateRight()
    {
        using var context = _fixture.CreateContext();
        var levelId = await SettingsTestFixture.SeedLevelAsync(context, "Tenant");
        await SettingsTestFixture.SeedDefinitionAsync(context, key: "Guarded", allowedLevelIds: levelId);
        var tenantId = Guid.NewGuid();
        _authorizer.AuthorizeWriteAsync(default!, default, default, default, default).ReturnsForAnyArgs(SettingsAuthorizationResult.Forbidden);
        _authorizer.AuthorizeDeleteAsync(default!, default, default, default, default).ReturnsForAnyArgs(SettingsAuthorizationResult.Allowed);

        var result = await CreateService(context).SetAsync("Guarded", "value", levelId, tenantId);

        result.StatusCode.Should().Be(403, "holding only the delete right must not allow setting");
        await _authorizer.DidNotReceiveWithAnyArgs().AuthorizeDeleteAsync(default!, default, default, default, default);
    }

    [Fact]
    public async Task DeleteValueAsync_Forbidden_ReturnsForbiddenAndKeepsValue()
    {
        using var context = _fixture.CreateContext();
        var levelId = await SettingsTestFixture.SeedLevelAsync(context, "System");
        var definition = await SettingsTestFixture.SeedDefinitionAsync(context, key: "Guarded", allowedLevelIds: levelId);
        var valueId = await SettingsTestFixture.SeedValueAsync(context, definition.Id, levelId, null, "keep");
        Decide(SettingsAuthorizationResult.Forbidden);

        var result = await CreateService(context).DeleteValueAsync(valueId);

        result.StatusCode.Should().Be(403);
        (await context.Set<SettingValue>().AnyAsync(v => v.Id == valueId)).Should().BeTrue();
        await _fixture.EventBus.DidNotReceiveWithAnyArgs().PublishAsync<SettingChangedEvent>(default!, default);
    }

    [Fact]
    public async Task DeleteValueAsync_Unauthenticated_Returns401()
    {
        using var context = _fixture.CreateContext();
        var levelId = await SettingsTestFixture.SeedLevelAsync(context, "System");
        var definition = await SettingsTestFixture.SeedDefinitionAsync(context, key: "Guarded", allowedLevelIds: levelId);
        var valueId = await SettingsTestFixture.SeedValueAsync(context, definition.Id, levelId, null, "keep");
        Decide(SettingsAuthorizationResult.Unauthenticated);

        var result = await CreateService(context).DeleteValueAsync(valueId);

        result.StatusCode.Should().Be(401);
    }

    [Fact]
    public async Task DeleteValueAsync_Allowed_PassesStoredKeyLevelAndScopeToAuthorizer()
    {
        using var context = _fixture.CreateContext();
        var levelId = await SettingsTestFixture.SeedLevelAsync(context, "Tenant");
        var definition = await SettingsTestFixture.SeedDefinitionAsync(context, key: "Guarded", allowedLevelIds: levelId);
        var tenantId = Guid.NewGuid();
        var valueId = await SettingsTestFixture.SeedValueAsync(context, definition.Id, levelId, tenantId, "x");
        Decide(SettingsAuthorizationResult.Allowed);

        var result = await CreateService(context).DeleteValueAsync(valueId);

        result.Success.Should().BeTrue();
        await _authorizer.Received(1).AuthorizeDeleteAsync("Guarded", levelId, "tenant", tenantId, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task DeleteValueAsync_NotFound_DoesNotCallAuthorizer()
    {
        using var context = _fixture.CreateContext();

        var result = await CreateService(context).DeleteValueAsync(Guid.NewGuid());

        result.StatusCode.Should().Be(404);
        await _authorizer.DidNotReceiveWithAnyArgs().AuthorizeDeleteAsync(default!, default, default, default, default);
    }

    public void Dispose() => _fixture.Dispose();
}
