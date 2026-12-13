using GroundUp.Core;
using GroundUp.Core.Abstractions;
using GroundUp.Core.Models;
using GroundUp.Core.Scopes;
using GroundUp.Repositories.Settings;
using GroundUp.Services.Settings;
using GroundUp.Tests.Unit.Repositories;
using GroundUp.Tests.Unit.Services.Settings.TestHelpers;
using NSubstitute;

namespace GroundUp.Tests.Unit.Services.Settings;

/// <summary>
/// GU-91: the settings service checks its user-facing reads itself, at the chain's most specific
/// scope, through <see cref="ISettingsAuthorizer.CanReadAsync"/>; application reads (GetAsync) are not checked.
/// </summary>
public sealed class SettingsServiceReadAuthorizationTests : IDisposable
{
    private readonly SettingsTestFixture _fixture = new();
    private readonly ISettingsAuthorizer _authorizer = Substitute.For<ISettingsAuthorizer>();
    private readonly SettingScopeEntry _workspace = new(Guid.NewGuid(), Guid.NewGuid());
    private readonly SettingScopeEntry _system = new(Guid.NewGuid(), ScopeIds.System);

    public SettingsServiceReadAuthorizationTests()
    {
        _fixture.ScopeChainProvider.GetScopeChainAsync(Arg.Any<CancellationToken>()).Returns([_workspace, _system]);
    }

    public void Dispose() => _fixture.Dispose();

    private SettingsService CreateService(TestSettingsDbContext context)
        => new(
            new SettingsRepository(context, SqliteUniqueConstraintDetector.Instance),
            _fixture.EventBus,
            _fixture.ScopeChainProvider,
            _fixture.MemoryCache,
            _fixture.CacheOptions,
            _fixture.CacheKeyTracker,
            _authorizer);

    private void CanRead(bool allowed)
        => _authorizer.CanReadAsync(new ScopeRef(_workspace.LevelId, _workspace.ScopeId), Arg.Any<CancellationToken>()).Returns(allowed);

    [Fact]
    public async Task GetAllForScopeAsync_NotAllowedAtTheMostSpecificScope_PermissionRequired()
    {
        CanRead(false);
        await using var context = _fixture.CreateContext();

        var result = await CreateService(context).GetAllForScopeAsync();

        Assert.False(result.Success);
        Assert.Equal(403, result.StatusCode);
        Assert.Equal(ErrorCodes.PermissionRequired, result.ErrorCode);
        Assert.Equal(["settings.read"], result.Errors);
    }

    [Fact]
    public async Task GetAllForScopeAsync_Allowed_Reads()
    {
        CanRead(true);
        await using var context = _fixture.CreateContext();

        var result = await CreateService(context).GetAllForScopeAsync();

        Assert.True(result.Success);
    }

    [Fact]
    public async Task GetGroupAsync_NotAllowed_PermissionRequired()
    {
        CanRead(false);
        await using var context = _fixture.CreateContext();

        var result = await CreateService(context).GetGroupAsync("any");

        Assert.Equal(ErrorCodes.PermissionRequired, result.ErrorCode);
    }

    [Fact]
    public async Task GetTypedValueAsync_NotAllowed_PermissionRequiredBeforeTheKeyIsLookedUp()
    {
        CanRead(false);
        await using var context = _fixture.CreateContext();

        var result = await CreateService(context).GetTypedValueAsync("no.such.key");

        Assert.Equal(403, result.StatusCode);
        Assert.Equal(ErrorCodes.PermissionRequired, result.ErrorCode);
    }

    [Fact]
    public async Task GetAsync_ApplicationRead_IsNotChecked()
    {
        CanRead(false);
        await using var context = _fixture.CreateContext();

        var result = await CreateService(context).GetAsync<string>("no.such.key");

        Assert.Equal(404, result.StatusCode);
        await _authorizer.DidNotReceiveWithAnyArgs().CanReadAsync(default);
    }

    [Fact]
    public async Task GetAllForScopeAsync_EmptyChain_NotChecked()
    {
        await using var context = _fixture.CreateContext();

        var result = await CreateService(context).GetAllForScopeAsync(Array.Empty<SettingScopeEntry>());

        Assert.True(result.Success);
        await _authorizer.DidNotReceiveWithAnyArgs().CanReadAsync(default);
    }
}
