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
    private static readonly Guid WorkspaceLevelId = Guid.NewGuid();
    private static readonly ScopeRef System = new(SystemLevelId, ScopeIds.System);
    private static readonly ScopeRef Tenant = new(TenantLevelId, Guid.NewGuid());
    private static readonly ScopeRef Workspace = new(WorkspaceLevelId, Guid.NewGuid());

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
        var workspaceNode = new ScopeNode(Workspace, "workspace", "Case A", Tenant);
        _chains.GetChainAsync(System, Arg.Any<CancellationToken>()).Returns(new ScopeChain([systemNode]));
        _chains.GetChainAsync(Tenant, Arg.Any<CancellationToken>()).Returns(new ScopeChain([tenantNode, systemNode]));
        _chains.GetChainAsync(Workspace, Arg.Any<CancellationToken>()).Returns(new ScopeChain([workspaceNode, tenantNode, systemNode]));
        InScope(Workspace);
    }

    private SettingsAuthorizer Create(bool withBootstrap = true)
        => new(_currentUser, _permissions, _chains, _currentScope, NullLogger<SettingsAuthorizer>.Instance,
            withBootstrap ? _bootstrap : null);

    private void InScope(ScopeRef? scope) => _currentScope.GetAsync(Arg.Any<CancellationToken>()).Returns(scope);

    private void SignedOut() => _currentUser.UserId.Returns(Guid.Empty);

    private void MakeSystemAdmin() => _permissions.IsSystemAdminAsync(_userId, Arg.Any<CancellationToken>()).Returns(true);

    private void Decide(string key, ScopeRef scope, EffectiveDecision decision)
        => _permissions.GetDecisionAtScopeAsync(_userId, key, scope, Arg.Any<CancellationToken>()).Returns(decision);

    private Task<SettingsAuthorizationResult> WriteAsync(ScopeRef scope, string levelKey = "workspace")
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
    public async Task Delete_SetupIncompleteAllowlistedKeyNoUser_Unauthenticated()
    {
        SignedOut();
        _bootstrap.IsCompleteAsync(Arg.Any<CancellationToken>()).Returns(false);

        var result = await Create().AuthorizeDeleteAsync(AllowlistedKey, SystemLevelId, ScopeLevelKeys.System, ScopeIds.System);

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

        Assert.Equal(SettingsAuthorizationResult.Unauthenticated, await WriteAsync(Workspace));
    }

    [Fact]
    public async Task Write_SystemAdminAtTheRequestScope_Allowed()
    {
        MakeSystemAdmin();

        Assert.Equal(SettingsAuthorizationResult.Allowed, await WriteAsync(Workspace));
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

        Assert.Equal(SettingsAuthorizationResult.Allowed, await WriteAsync(Workspace));
    }

    [Fact]
    public async Task Write_ManageAtTheScope_Allowed()
    {
        Decide(PermissionKeysAuth.SettingsManage, Workspace, EffectiveDecision.Allowed);

        Assert.Equal(SettingsAuthorizationResult.Allowed, await WriteAsync(Workspace));
    }

    [Fact]
    public async Task Write_ManageAtTheParentWithoutBelow_Forbidden()
    {
        Decide(PermissionKeysAuth.SettingsManage, Tenant, EffectiveDecision.Allowed);

        Assert.Equal(SettingsAuthorizationResult.Forbidden, await WriteAsync(Workspace));
    }

    [Fact]
    public async Task Write_ManageBelowAtTheParent_Allowed()
    {
        Decide(PermissionKeysAuth.SettingsManageBelow, Tenant, EffectiveDecision.Allowed);

        Assert.Equal(SettingsAuthorizationResult.Allowed, await WriteAsync(Workspace));
    }

    [Fact]
    public async Task Write_ManageBelowAtTheGrandparent_Allowed()
    {
        InScope(System);
        Decide(PermissionKeysAuth.SettingsManageBelow, System, EffectiveDecision.Allowed);

        Assert.Equal(SettingsAuthorizationResult.Allowed, await WriteAsync(Workspace));
    }

    [Fact]
    public async Task Write_ManageBelowAtTheScopeItself_DoesNotCount()
    {
        Decide(PermissionKeysAuth.SettingsManageBelow, Workspace, EffectiveDecision.Allowed);

        Assert.Equal(SettingsAuthorizationResult.Forbidden, await WriteAsync(Workspace));
    }

    [Fact]
    public async Task Write_DenyAtTheScope_BeatsManageBelowAbove()
    {
        Decide(PermissionKeysAuth.SettingsManage, Workspace, EffectiveDecision.Denied);
        Decide(PermissionKeysAuth.SettingsManageBelow, Tenant, EffectiveDecision.Allowed);

        Assert.Equal(SettingsAuthorizationResult.Forbidden, await WriteAsync(Workspace));
    }

    [Fact]
    public async Task Write_ManageBelowDeniedAtTheParent_RefusedEvenIfAllowedHigher()
    {
        InScope(System);
        Decide(PermissionKeysAuth.SettingsManageBelow, Tenant, EffectiveDecision.Denied);
        Decide(PermissionKeysAuth.SettingsManageBelow, System, EffectiveDecision.Allowed);

        Assert.Equal(SettingsAuthorizationResult.Forbidden, await WriteAsync(Workspace));
    }

    [Fact]
    public async Task Write_AboveTheRequestScopeWithPermission_Forbidden()
    {
        Decide(PermissionKeysAuth.SettingsManage, Tenant, EffectiveDecision.Allowed);

        Assert.Equal(SettingsAuthorizationResult.Forbidden, await WriteAsync(Tenant, ScopeLevelKeys.Tenant));
    }

    [Fact]
    public async Task Write_NoRequestScope_Forbidden()
    {
        InScope(null);
        Decide(PermissionKeysAuth.SettingsManage, Workspace, EffectiveDecision.Allowed);

        Assert.Equal(SettingsAuthorizationResult.Forbidden, await WriteAsync(Workspace));
    }

    [Fact]
    public async Task Write_UnknownScope_Forbidden()
    {
        var unknown = new ScopeRef(WorkspaceLevelId, Guid.NewGuid());
        MakeSystemAdmin();

        Assert.Equal(SettingsAuthorizationResult.Forbidden, await WriteAsync(unknown));
    }

    [Fact]
    public async Task Delete_ManageAtTheScope_Allowed()
    {
        Decide(PermissionKeysAuth.SettingsManage, Workspace, EffectiveDecision.Allowed);

        var result = await Create().AuthorizeDeleteAsync(SessionKey, WorkspaceLevelId, "workspace", Workspace.ScopeId);

        Assert.Equal(SettingsAuthorizationResult.Allowed, result);
    }

    [Fact]
    public async Task CanManage_SameRulesWithoutLogging()
    {
        Decide(PermissionKeysAuth.SettingsManageBelow, Tenant, EffectiveDecision.Allowed);

        Assert.True(await Create().CanManageAsync(Workspace));
        Assert.False(await Create().CanManageAsync(Tenant));
    }

    // ── Reads ─────────────────────────────────────────────────────

    [Theory]
    [InlineData(PermissionKeysAuth.SettingsRead)]
    [InlineData(PermissionKeysAuth.SettingsManage)]
    public async Task CanRead_ReadOrManageAtTheScope_True(string key)
    {
        Decide(key, Workspace, EffectiveDecision.Allowed);

        Assert.True(await Create().CanReadAsync(Workspace));
    }

    [Theory]
    [InlineData(PermissionKeysAuth.SettingsReadBelow)]
    [InlineData(PermissionKeysAuth.SettingsManageBelow)]
    public async Task CanRead_ReadOrManageBelowAbove_True(string key)
    {
        Decide(key, Tenant, EffectiveDecision.Allowed);

        Assert.True(await Create().CanReadAsync(Workspace));
    }

    [Fact]
    public async Task CanRead_ReadDeniedAtTheScope_BeatsReadBelowAbove()
    {
        Decide(PermissionKeysAuth.SettingsRead, Workspace, EffectiveDecision.Denied);
        Decide(PermissionKeysAuth.SettingsManage, Workspace, EffectiveDecision.Allowed);
        Decide(PermissionKeysAuth.SettingsReadBelow, Tenant, EffectiveDecision.Allowed);

        Assert.False(await Create().CanReadAsync(Workspace));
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
        Assert.False(await Create().CanReadAsync(Workspace));
    }

    [Fact]
    public async Task CanRead_SignedOut_False()
    {
        SignedOut();

        Assert.False(await Create().CanReadAsync(Workspace));
    }

    // ── Children in the settings tree ─────────────────────────────

    [Theory]
    [InlineData(PermissionKeysAuth.SettingsReadBelow)]
    [InlineData(PermissionKeysAuth.SettingsManageBelow)]
    [InlineData(PermissionKeysAuth.ScopesManageBelow)]
    public async Task SeesAllChildren_BelowRightAtTheParent_True(string key)
    {
        Decide(key, Tenant, EffectiveDecision.Allowed);

        Assert.True(await Create().SeesAllChildrenAsync(Tenant));
    }

    [Fact]
    public async Task SeesAllChildren_BelowRightAboveTheParent_True()
    {
        Decide(PermissionKeysAuth.SettingsReadBelow, System, EffectiveDecision.Allowed);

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
