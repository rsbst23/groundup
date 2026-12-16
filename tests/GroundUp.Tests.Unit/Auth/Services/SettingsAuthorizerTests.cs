using GroundUp.Auth.Core;
using GroundUp.Auth.Core.Enums;
using GroundUp.Auth.Services;
using GroundUp.Auth.Services.Settings;
using GroundUp.Core.Abstractions;
using GroundUp.Core.Enums;
using GroundUp.Core.Scopes;
using GroundUp.Services.Settings;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace GroundUp.Tests.Unit.Auth.Services;

/// <summary>
/// <see cref="SettingsAuthorizer"/> (GU-91 design §2): the setup exception, read and manage rights at
/// a scope or "below" rights above it, a Deny at the scope beating a right above, read-only above the
/// request's scope, and who sees every child in the settings tree. The chain is System › Acme › Case A.
/// </summary>
public sealed class SettingsAuthorizerTests
{
    private const string AllowlistedKey = "auth.keycloak.public-base-url";
    private const string SessionKey = "auth.session.token-lifetime-minutes";

    private static readonly Guid SystemLevelId = Guid.NewGuid();
    private static readonly Guid TenantLevelId = Guid.NewGuid();
    private static readonly Guid TeamLevelId = Guid.NewGuid();
    private static readonly ScopeRef System = new(SystemLevelId, ScopeIds.System);
    private static readonly ScopeRef Tenant = new(TenantLevelId, Guid.NewGuid());
    private static readonly ScopeRef Team = new(TeamLevelId, Guid.NewGuid());

    private readonly ICurrentUser _currentUser = Substitute.For<ICurrentUser>();
    private readonly IPermissionService _permissions = Substitute.For<IPermissionService>();
    private readonly IScopeChainService _chains = Substitute.For<IScopeChainService>();
    private readonly ICurrentScope _currentScope = Substitute.For<ICurrentScope>();
    private readonly IBootstrapStateService _bootstrap = Substitute.For<IBootstrapStateService>();
    private readonly Guid _userId = Guid.NewGuid();

    public SettingsAuthorizerTests()
    {
        _currentUser.UserId.Returns(_userId);
        _bootstrap.IsCompleteAsync(Arg.Any<CancellationToken>()).Returns(true);
        // Nothing granted unless a test says so (the enum's default is Allowed)
        _permissions.GetDecisionAtScopeAsync(default, default!, default).ReturnsForAnyArgs(EffectiveDecision.NotGranted);

        var systemNode = new ScopeNode(System, ScopeLevelKeys.System, "System", null);
        var tenantNode = new ScopeNode(Tenant, ScopeLevelKeys.Tenant, "Acme", System);
        var teamNode = new ScopeNode(Team, "team", "Case A", Tenant);
        _chains.GetChainAsync(System, Arg.Any<CancellationToken>()).Returns(new ScopeChain([systemNode]));
        _chains.GetChainAsync(Tenant, Arg.Any<CancellationToken>()).Returns(new ScopeChain([tenantNode, systemNode]));
        _chains.GetChainAsync(Team, Arg.Any<CancellationToken>()).Returns(new ScopeChain([teamNode, tenantNode, systemNode]));
        InScope(Team);
    }

    private SettingsAuthorizer Create(bool withBootstrap = true)
        => new(_currentUser, _permissions, _chains, _currentScope, NullLogger<SettingsAuthorizer>.Instance,
            withBootstrap ? _bootstrap : null);

    private void InScope(ScopeRef? scope) => _currentScope.GetAsync(Arg.Any<CancellationToken>()).Returns(scope);

    private void SignedOut() => _currentUser.UserId.Returns(Guid.Empty);

    private void MakeSystemAdmin() => _permissions.IsSystemAdminAsync(_userId, Arg.Any<CancellationToken>()).Returns(true);

    private void Decide(string key, ScopeRef scope, EffectiveDecision decision)
        => _permissions.GetDecisionAtScopeAsync(_userId, key, scope, Arg.Any<CancellationToken>()).Returns(decision);

    private Task<SettingsAuthorizationResult> WriteAsync(ScopeRef scope, string levelKey = "team")
        => Create().AuthorizeWriteAsync(SessionKey, scope.LevelId, levelKey, scope.ScopeId);

    // ── Setup exception ───────────────────────────────────────────

    [Fact]
    public async Task Write_SetupIncompleteAllowlistedKeySystemLevelNoUser_Allowed()
    {
        SignedOut();
        _bootstrap.IsCompleteAsync(Arg.Any<CancellationToken>()).Returns(false);

        var result = await Create().AuthorizeWriteAsync(AllowlistedKey, SystemLevelId, ScopeLevelKeys.System, ScopeIds.System);

        Assert.Equal(SettingsAuthorizationResult.Allowed, result);
    }

    [Fact]
    public async Task Write_SetupCompleteAllowlistedKeyNoUser_Unauthenticated()
    {
        SignedOut();

        var result = await Create().AuthorizeWriteAsync(AllowlistedKey, SystemLevelId, ScopeLevelKeys.System, ScopeIds.System);

        Assert.Equal(SettingsAuthorizationResult.Unauthenticated, result);
    }

    [Fact]
    public async Task Write_SetupIncompleteKeyNotAllowlisted_Unauthenticated()
    {
        SignedOut();
        _bootstrap.IsCompleteAsync(Arg.Any<CancellationToken>()).Returns(false);

        var result = await Create().AuthorizeWriteAsync(SessionKey, SystemLevelId, ScopeLevelKeys.System, ScopeIds.System);

        Assert.Equal(SettingsAuthorizationResult.Unauthenticated, result);
    }

    [Fact]
    public async Task Write_SetupIncompleteAllowlistedKeyAtTenantLevel_NotAllowed()
    {
        SignedOut();
        _bootstrap.IsCompleteAsync(Arg.Any<CancellationToken>()).Returns(false);

        var result = await Create().AuthorizeWriteAsync(AllowlistedKey, TenantLevelId, ScopeLevelKeys.Tenant, Tenant.ScopeId);

        Assert.Equal(SettingsAuthorizationResult.Unauthenticated, result);
    }

    [Fact]
    public async Task Write_SetupIncompleteAllowlistedKeyWithOtherScope_NotAllowed()
    {
        SignedOut();
        _bootstrap.IsCompleteAsync(Arg.Any<CancellationToken>()).Returns(false);

        var result = await Create().AuthorizeWriteAsync(AllowlistedKey, SystemLevelId, ScopeLevelKeys.System, Guid.NewGuid());

        Assert.Equal(SettingsAuthorizationResult.Unauthenticated, result);
    }

    [Fact]
    public async Task Delete_SetupIncompleteAllowlistedKeyNoUser_Allowed()
    {
        // The wizard stores "no domain" as an empty value, which clears (GU-118): the same exception as a write
        SignedOut();
        _bootstrap.IsCompleteAsync(Arg.Any<CancellationToken>()).Returns(false);

        var result = await Create().AuthorizeDeleteAsync(AllowlistedKey, SystemLevelId, ScopeLevelKeys.System, ScopeIds.System);

        Assert.Equal(SettingsAuthorizationResult.Allowed, result);
    }

    [Fact]
    public async Task Delete_SetupCompleteAllowlistedKeyNoUser_Unauthenticated()
    {
        SignedOut();

        var result = await Create().AuthorizeDeleteAsync(AllowlistedKey, SystemLevelId, ScopeLevelKeys.System, ScopeIds.System);

        Assert.Equal(SettingsAuthorizationResult.Unauthenticated, result);
    }

    [Fact]
    public async Task Delete_SetupIncompleteKeyNotAllowlisted_Unauthenticated()
    {
        SignedOut();
        _bootstrap.IsCompleteAsync(Arg.Any<CancellationToken>()).Returns(false);

        var result = await Create().AuthorizeDeleteAsync(SessionKey, SystemLevelId, ScopeLevelKeys.System, ScopeIds.System);

        Assert.Equal(SettingsAuthorizationResult.Unauthenticated, result);
    }

    [Fact]
    public async Task Delete_SetupIncompleteAllowlistedKeyAtTenantLevel_NotAllowed()
    {
        SignedOut();
        _bootstrap.IsCompleteAsync(Arg.Any<CancellationToken>()).Returns(false);

        var result = await Create().AuthorizeDeleteAsync(AllowlistedKey, TenantLevelId, ScopeLevelKeys.Tenant, Tenant.ScopeId);

        Assert.Equal(SettingsAuthorizationResult.Unauthenticated, result);
    }

    [Fact]
    public async Task Write_BootstrapStateThrows_FailsClosed()
    {
        SignedOut();
        _bootstrap.IsCompleteAsync(Arg.Any<CancellationToken>()).ThrowsAsync(new InvalidOperationException("db down"));

        var result = await Create().AuthorizeWriteAsync(AllowlistedKey, SystemLevelId, ScopeLevelKeys.System, ScopeIds.System);

        Assert.Equal(SettingsAuthorizationResult.Unauthenticated, result);
    }

    [Fact]
    public async Task Write_NoBootstrapServiceRegistered_SetupExceptionNeverApplies()
    {
        SignedOut();

        var result = await Create(withBootstrap: false)
            .AuthorizeWriteAsync(AllowlistedKey, SystemLevelId, ScopeLevelKeys.System, ScopeIds.System);

        Assert.Equal(SettingsAuthorizationResult.Unauthenticated, result);
    }

    [Fact]
    public async Task Write_NonAllowlistedKey_DoesNotReadBootstrapState()
    {
        SignedOut();

        await Create().AuthorizeWriteAsync(SessionKey, SystemLevelId, ScopeLevelKeys.System, ScopeIds.System);

        await _bootstrap.DidNotReceive().IsCompleteAsync(Arg.Any<CancellationToken>());
    }

    // ── Writes ────────────────────────────────────────────────────

    [Fact]
    public async Task Write_NoUser_Unauthenticated()
    {
        SignedOut();

        Assert.Equal(SettingsAuthorizationResult.Unauthenticated, await WriteAsync(Team));
    }

    [Fact]
    public async Task Write_SystemAdminAtTheRequestScope_Allowed()
    {
        MakeSystemAdmin();

        Assert.Equal(SettingsAuthorizationResult.Allowed, await WriteAsync(Team));
    }

    [Fact]
    public async Task Write_SystemAdminAboveTheRequestScope_Forbidden()
    {
        MakeSystemAdmin();

        Assert.Equal(SettingsAuthorizationResult.Forbidden, await WriteAsync(Tenant, ScopeLevelKeys.Tenant));
    }

    [Fact]
    public async Task Write_SystemAdminInASystemRequest_AllowedBelow()
    {
        MakeSystemAdmin();
        InScope(System);

        Assert.Equal(SettingsAuthorizationResult.Allowed, await WriteAsync(Team));
    }

    [Fact]
    public async Task Write_UpdateAtTheScope_Allowed()
    {
        Decide(PermissionKeysAuth.SettingsUpdate, Team, EffectiveDecision.Allowed);

        Assert.Equal(SettingsAuthorizationResult.Allowed, await WriteAsync(Team));
    }

    [Theory]
    [InlineData(PermissionKeysAuth.SettingsRead)]
    [InlineData(PermissionKeysAuth.SettingsDelete)]
    [InlineData(PermissionKeysAuth.SettingsBelowUpdate)]
    public async Task Write_AnotherKeyAtTheScope_DoesNotAllowIt(string key)
    {
        // One key per operation, never implied (GU-118): only settings.update sets a value
        Decide(key, Team, EffectiveDecision.Allowed);

        Assert.Equal(SettingsAuthorizationResult.Forbidden, await WriteAsync(Team));
    }

    [Fact]
    public async Task Write_UpdateAtTheParentWithoutBelow_Forbidden()
    {
        Decide(PermissionKeysAuth.SettingsUpdate, Tenant, EffectiveDecision.Allowed);

        Assert.Equal(SettingsAuthorizationResult.Forbidden, await WriteAsync(Team));
    }

    [Fact]
    public async Task Write_BelowUpdateAtTheParent_Allowed()
    {
        Decide(PermissionKeysAuth.SettingsBelowUpdate, Tenant, EffectiveDecision.Allowed);

        Assert.Equal(SettingsAuthorizationResult.Allowed, await WriteAsync(Team));
    }

    [Theory]
    [InlineData(PermissionKeysAuth.SettingsBelowRead)]
    [InlineData(PermissionKeysAuth.SettingsBelowDelete)]
    [InlineData(PermissionKeysAuth.SettingsUpdate)]
    public async Task Write_AnotherKeyAtTheParent_DoesNotAllowIt(string key)
    {
        Decide(key, Tenant, EffectiveDecision.Allowed);

        Assert.Equal(SettingsAuthorizationResult.Forbidden, await WriteAsync(Team));
    }

    [Fact]
    public async Task Write_BelowUpdateAtTheGrandparent_Allowed()
    {
        InScope(System);
        Decide(PermissionKeysAuth.SettingsBelowUpdate, System, EffectiveDecision.Allowed);

        Assert.Equal(SettingsAuthorizationResult.Allowed, await WriteAsync(Team));
    }

    [Fact]
    public async Task Write_BelowUpdateAtTheScopeItself_DoesNotCount()
    {
        Decide(PermissionKeysAuth.SettingsBelowUpdate, Team, EffectiveDecision.Allowed);

        Assert.Equal(SettingsAuthorizationResult.Forbidden, await WriteAsync(Team));
    }

    [Fact]
    public async Task Write_DenyAtTheScope_BeatsBelowUpdateAbove()
    {
        Decide(PermissionKeysAuth.SettingsUpdate, Team, EffectiveDecision.Denied);
        Decide(PermissionKeysAuth.SettingsBelowUpdate, Tenant, EffectiveDecision.Allowed);

        Assert.Equal(SettingsAuthorizationResult.Forbidden, await WriteAsync(Team));
    }

    [Fact]
    public async Task Write_BelowUpdateDeniedAtTheParent_RefusedEvenIfAllowedHigher()
    {
        InScope(System);
        Decide(PermissionKeysAuth.SettingsBelowUpdate, Tenant, EffectiveDecision.Denied);
        Decide(PermissionKeysAuth.SettingsBelowUpdate, System, EffectiveDecision.Allowed);

        Assert.Equal(SettingsAuthorizationResult.Forbidden, await WriteAsync(Team));
    }

    [Fact]
    public async Task Write_AboveTheRequestScopeWithPermission_Forbidden()
    {
        Decide(PermissionKeysAuth.SettingsUpdate, Tenant, EffectiveDecision.Allowed);

        Assert.Equal(SettingsAuthorizationResult.Forbidden, await WriteAsync(Tenant, ScopeLevelKeys.Tenant));
    }

    [Fact]
    public async Task Write_NoRequestScope_Forbidden()
    {
        InScope(null);
        Decide(PermissionKeysAuth.SettingsUpdate, Team, EffectiveDecision.Allowed);

        Assert.Equal(SettingsAuthorizationResult.Forbidden, await WriteAsync(Team));
    }

    [Fact]
    public async Task Write_UnknownScope_Forbidden()
    {
        var unknown = new ScopeRef(TeamLevelId, Guid.NewGuid());
        MakeSystemAdmin();

        Assert.Equal(SettingsAuthorizationResult.Forbidden, await WriteAsync(unknown));
    }

    // -- Deletes: settings.delete, never settings.update --

    [Fact]
    public async Task Delete_DeleteAtTheScope_Allowed()
    {
        Decide(PermissionKeysAuth.SettingsDelete, Team, EffectiveDecision.Allowed);

        var result = await Create().AuthorizeDeleteAsync(SessionKey, TeamLevelId, "team", Team.ScopeId);

        Assert.Equal(SettingsAuthorizationResult.Allowed, result);
    }

    [Theory]
    [InlineData(PermissionKeysAuth.SettingsRead)]
    [InlineData(PermissionKeysAuth.SettingsUpdate)]
    [InlineData(PermissionKeysAuth.SettingsBelowDelete)]
    public async Task Delete_AnotherKeyAtTheScope_DoesNotAllowIt(string key)
    {
        Decide(key, Team, EffectiveDecision.Allowed);

        var result = await Create().AuthorizeDeleteAsync(SessionKey, TeamLevelId, "team", Team.ScopeId);

        Assert.Equal(SettingsAuthorizationResult.Forbidden, result);
    }

    [Fact]
    public async Task Delete_BelowDeleteAtTheParent_Allowed()
    {
        Decide(PermissionKeysAuth.SettingsBelowDelete, Tenant, EffectiveDecision.Allowed);

        var result = await Create().AuthorizeDeleteAsync(SessionKey, TeamLevelId, "team", Team.ScopeId);

        Assert.Equal(SettingsAuthorizationResult.Allowed, result);
    }

    [Fact]
    public async Task Delete_BelowUpdateAtTheParent_Forbidden()
    {
        Decide(PermissionKeysAuth.SettingsBelowUpdate, Tenant, EffectiveDecision.Allowed);

        var result = await Create().AuthorizeDeleteAsync(SessionKey, TeamLevelId, "team", Team.ScopeId);

        Assert.Equal(SettingsAuthorizationResult.Forbidden, result);
    }

    [Fact]
    public async Task CanUpdate_SameRulesWithoutLogging()
    {
        Decide(PermissionKeysAuth.SettingsBelowUpdate, Tenant, EffectiveDecision.Allowed);

        Assert.True(await Create().CanUpdateAsync(Team));
        Assert.False(await Create().CanUpdateAsync(Tenant));
    }

    [Fact]
    public async Task CanDelete_SameRulesWithoutLogging()
    {
        Decide(PermissionKeysAuth.SettingsBelowDelete, Tenant, EffectiveDecision.Allowed);

        Assert.True(await Create().CanDeleteAsync(Team));
        Assert.False(await Create().CanDeleteAsync(Tenant));
    }

    [Fact]
    public async Task CanUpdateAndCanDelete_AreSeparateRights()
    {
        Decide(PermissionKeysAuth.SettingsUpdate, Team, EffectiveDecision.Allowed);

        Assert.True(await Create().CanUpdateAsync(Team));
        Assert.False(await Create().CanDeleteAsync(Team));
    }

    // -- Reads: settings.read at the scope, settings.below.read above --

    [Fact]
    public async Task CanRead_ReadAtTheScope_True()
    {
        Decide(PermissionKeysAuth.SettingsRead, Team, EffectiveDecision.Allowed);

        Assert.True(await Create().CanReadAsync(Team));
    }

    [Theory]
    [InlineData(PermissionKeysAuth.SettingsUpdate)]
    [InlineData(PermissionKeysAuth.SettingsDelete)]
    [InlineData(PermissionKeysAuth.SettingsBelowRead)]
    public async Task CanRead_AnotherKeyAtTheScope_DoesNotAllowIt(string key)
    {
        // Setting a value does not allow reading it (GU-118: nothing implied)
        Decide(key, Team, EffectiveDecision.Allowed);

        Assert.False(await Create().CanReadAsync(Team));
    }

    [Fact]
    public async Task CanRead_BelowReadAbove_True()
    {
        Decide(PermissionKeysAuth.SettingsBelowRead, Tenant, EffectiveDecision.Allowed);

        Assert.True(await Create().CanReadAsync(Team));
    }

    [Theory]
    [InlineData(PermissionKeysAuth.SettingsBelowUpdate)]
    [InlineData(PermissionKeysAuth.SettingsBelowDelete)]
    [InlineData(PermissionKeysAuth.SettingsRead)]
    public async Task CanRead_AnotherKeyAbove_DoesNotAllowIt(string key)
    {
        Decide(key, Tenant, EffectiveDecision.Allowed);

        Assert.False(await Create().CanReadAsync(Team));
    }

    [Fact]
    public async Task CanRead_ReadDeniedAtTheScope_BeatsBelowReadAbove()
    {
        Decide(PermissionKeysAuth.SettingsRead, Team, EffectiveDecision.Denied);
        Decide(PermissionKeysAuth.SettingsBelowRead, Tenant, EffectiveDecision.Allowed);

        Assert.False(await Create().CanReadAsync(Team));
    }

    [Fact]
    public async Task CanRead_AboveTheRequestScope_Allowed()
    {
        Decide(PermissionKeysAuth.SettingsRead, Tenant, EffectiveDecision.Allowed);

        Assert.True(await Create().CanReadAsync(Tenant));
    }

    [Fact]
    public async Task CanRead_NothingGranted_False()
    {
        Assert.False(await Create().CanReadAsync(Team));
    }

    [Fact]
    public async Task CanRead_SignedOut_False()
    {
        SignedOut();

        Assert.False(await Create().CanReadAsync(Team));
    }

    // -- Children in the settings tree --

    [Theory]
    [InlineData(PermissionKeysAuth.SettingsBelowRead)]
    [InlineData(PermissionKeysAuth.ScopesDelegate)]
    public async Task SeesAllChildren_BelowRightAtTheParent_True(string key)
    {
        Decide(key, Tenant, EffectiveDecision.Allowed);

        Assert.True(await Create().SeesAllChildrenAsync(Tenant));
    }

    [Theory]
    [InlineData(PermissionKeysAuth.SettingsBelowUpdate)]
    [InlineData(PermissionKeysAuth.SettingsBelowDelete)]
    public async Task SeesAllChildren_ChangingBelowWithoutReadingBelow_False(string key)
    {
        // Changing settings below does not let someone see which scopes are below (GU-118: nothing implied)
        Decide(key, Tenant, EffectiveDecision.Allowed);

        Assert.False(await Create().SeesAllChildrenAsync(Tenant));
    }

    [Fact]
    public async Task SeesAllChildren_BelowRightAboveTheParent_True()
    {
        Decide(PermissionKeysAuth.SettingsBelowRead, System, EffectiveDecision.Allowed);

        Assert.True(await Create().SeesAllChildrenAsync(Tenant));
    }

    [Fact]
    public async Task SeesAllChildren_SystemAdmin_True()
    {
        MakeSystemAdmin();

        Assert.True(await Create().SeesAllChildrenAsync(Tenant));
    }

    [Fact]
    public async Task SeesAllChildren_ReadAtTheParentOnly_False()
    {
        Decide(PermissionKeysAuth.SettingsRead, Tenant, EffectiveDecision.Allowed);

        Assert.False(await Create().SeesAllChildrenAsync(Tenant));
    }

    [Fact]
    public async Task SeesAllChildren_SignedOut_False()
    {
        SignedOut();

        Assert.False(await Create().SeesAllChildrenAsync(Tenant));
    }
    // ── Registration ──────────────────────────────────────────────

    [Fact]
    public void AddGroundUpAuth_AfterSettings_ReplacesDefaultAuthorizer()
    {
        var services = new ServiceCollection();
        services.AddGroundUpSettings();

        services.AddGroundUpAuth(_ => { });

        var descriptor = Assert.Single(services, d => d.ServiceType == typeof(ISettingsAuthorizer));
        Assert.Equal(typeof(SettingsAuthorizer), descriptor.ImplementationType);
    }

    [Fact]
    public void AddGroundUpAuth_BeforeSettings_KeepsEnforcingAuthorizer()
    {
        var services = new ServiceCollection();
        services.AddGroundUpAuth(_ => { });

        services.AddGroundUpSettings();

        var descriptor = Assert.Single(services, d => d.ServiceType == typeof(ISettingsAuthorizer));
        Assert.Equal(typeof(SettingsAuthorizer), descriptor.ImplementationType);
    }
}
