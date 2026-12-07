using System.Security.Claims;
using FluentAssertions;
using GroundUp.Auth.Core.Dtos;
using GroundUp.Auth.Core.Enums;
using GroundUp.Auth.Data.Abstractions;
using GroundUp.Auth.Services;
using GroundUp.Auth.Services.Session;
using GroundUp.Auth.Services.Token;
using GroundUp.Core;
using GroundUp.Core.Abstractions;
using GroundUp.Core.Dtos.Scopes;
using GroundUp.Core.Models;
using GroundUp.Core.Results;
using GroundUp.Core.Scopes;
using NSubstitute;

namespace GroundUp.Tests.Unit.Auth.Services.Token;

/// <summary>
/// Tests for the scope parts of <see cref="AuthSessionService"/> (GU-105 task 4): set-scope, refresh
/// keeping <c>scp</c>, the picker list and the <c>/auth/me</c> scope, with the final entry rule of
/// GU-105 task 9 (design §6): a System Admin, a member, a role counted there, or the right to manage below.
/// </summary>
public sealed class AuthSessionServiceScopeTests
{
    private static readonly ScopeLevelDto System = new(Guid.NewGuid(), "system", "System", null, null, false, false, 0);
    private static readonly ScopeLevelDto Tenant = new(Guid.NewGuid(), "tenant", "Tenant", null, System.Id, true, true, 1);
    private static readonly ScopeLevelDto Workspace = new(Guid.NewGuid(), "workspace", "Workspace", null, Tenant.Id, false, false, 2);

    private readonly IUserTenantRepository _memberships = Substitute.For<IUserTenantRepository>();
    private readonly ITokenService _tokens = Substitute.For<ITokenService>();
    private readonly ISessionPolicyProvider _policies = Substitute.For<ISessionPolicyProvider>();
    private readonly IScopeLevelRegistry _levels = Substitute.For<IScopeLevelRegistry>();
    private readonly IScopeChainService _chains = Substitute.For<IScopeChainService>();
    private readonly IScopeHierarchy _workspaces = Substitute.For<IScopeHierarchy>();
    private readonly IMembershipRepository _scoped = Substitute.For<IMembershipRepository>();
    private readonly IPermissionService _permissions = Substitute.For<IPermissionService>();
    private readonly AuthSessionService _sut;

    private readonly Guid _userId = Guid.NewGuid();
    private readonly Guid _tenantId = Guid.NewGuid();
    private readonly Guid _otherTenantId = Guid.NewGuid();
    private readonly Guid _workspaceId = Guid.NewGuid();
    private readonly DateTimeOffset _authTime = DateTimeOffset.UtcNow.AddMinutes(-30);
    private List<Claim>? _issuedClaims;
    private Guid? _issuedTenant;

    public AuthSessionServiceScopeTests()
    {
        var policy = new SessionPolicy(TimeSpan.FromMinutes(60), TimeSpan.FromMinutes(480));
        _policies.GetSystemPolicyAsync(Arg.Any<CancellationToken>()).Returns(policy);
        _policies.GetPolicyForTenantAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(policy);

        foreach (var level in new[] { System, Tenant, Workspace })
        {
            _levels.GetAsync(level.Key, Arg.Any<CancellationToken>()).Returns(level);
            _levels.GetAsync(level.Id, Arg.Any<CancellationToken>()).Returns(level);
        }

        _workspaces.LevelKey.Returns("workspace");

        _chains.GetChainAsync(new ScopeRef(Workspace.Id, _workspaceId), Arg.Any<CancellationToken>())
            .Returns(WorkspaceChain(_workspaceId, _tenantId));
        _chains.GetChainAsync(new ScopeRef(Tenant.Id, _tenantId), Arg.Any<CancellationToken>())
            .Returns(TenantChain(_tenantId));

        _tokens.GenerateTokenAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<IEnumerable<Claim>?>())
            .Returns(call =>
            {
                _issuedTenant = call.ArgAt<Guid>(1);
                _issuedClaims = call.ArgAt<IEnumerable<Claim>?>(2)?.ToList();
                return "token";
            });

        _chains.GetChainAsync(new ScopeRef(System.Id, ScopeIds.System), Arg.Any<CancellationToken>())
            .Returns(new ScopeChain([SystemNode()]));
        _tokens.GenerateTenantlessTokenAsync(Arg.Any<Guid>(), Arg.Any<IEnumerable<Claim>?>()).Returns("tenantless");

        GivenMemberships(new UserTenantDto(Guid.NewGuid(), _userId, _tenantId, "ext", MembershipStatus.Active));

        // GU-105 design §6: the user is an Active member of the tenant and of the workspace, holds no
        // role counted elsewhere and is not a System Admin
        _scoped.GetAsync(Arg.Any<Guid>(), Arg.Any<ScopeRef>(), Arg.Any<CancellationToken>())
            .Returns(OperationResult<MembershipDto>.NotFound());
        GivenScopedMember(new ScopeRef(Tenant.Id, _tenantId));
        GivenScopedMember(new ScopeRef(Workspace.Id, _workspaceId));
        _permissions.GetEffectivePermissionsAsync(Arg.Any<Guid>(), Arg.Any<ScopeRef>(), Arg.Any<CancellationToken>())
            .Returns(new EffectivePermissionsReport(false, null, [], EffectivePermissions.None));

        _sut = new AuthSessionService(
            _memberships,
            Substitute.For<ITenantRepository>(),
            _tokens,
            _policies,
            Substitute.For<IUserRepository>(),
            _levels,
            _chains,
            [_workspaces],
            _scoped,
            _permissions);
    }

    // --- SetScopeAsync ---

    [Fact]
    public async Task SetScopeAsync_WorkspaceMember_IssuesTokenWithTidAndScpAndKeepsAuthTime()
    {
        var result = await _sut.SetScopeAsync(_userId, "workspace", _workspaceId, _authTime);

        result.Success.Should().BeTrue();
        result.Data.Should().Be("token");
        _issuedTenant.Should().Be(_tenantId);
        _issuedClaims.Should().Contain(c => c.Type == "scp" && c.Value == $"workspace:{_workspaceId}");
        _issuedClaims.Should().Contain(c => c.Type == "auth_time" && c.Value == _authTime.ToUnixTimeSeconds().ToString());
    }

    [Fact]
    public async Task SetScopeAsync_UnknownLevel_Is404()
    {
        var result = await _sut.SetScopeAsync(_userId, "galaxy", _workspaceId, _authTime);

        result.StatusCode.Should().Be(404);
        await _tokens.DidNotReceiveWithAnyArgs().GenerateTokenAsync(default, default, default);
    }

    [Fact]
    public async Task SetScopeAsync_SystemScope_NotASystemMember_Is403()
    {
        var result = await _sut.SetScopeAsync(_userId, "system", ScopeIds.System, _authTime);

        result.StatusCode.Should().Be(403);
        await _tokens.DidNotReceiveWithAnyArgs().GenerateTenantlessTokenAsync(default, default);
    }

    [Fact]
    public async Task SetScopeAsync_SystemScope_SystemAdmin_IssuesATenantlessToken()
    {
        _permissions.IsSystemAdminAsync(_userId, Arg.Any<CancellationToken>()).Returns(true);

        var result = await _sut.SetScopeAsync(_userId, "system", ScopeIds.System, _authTime);

        result.Data.Should().Be("tenantless");
    }

    [Fact]
    public async Task SetScopeAsync_SystemScope_SystemMember_IssuesATenantlessToken()
    {
        GivenScopedMember(new ScopeRef(System.Id, ScopeIds.System));

        (await _sut.SetScopeAsync(_userId, "system", ScopeIds.System, _authTime)).Data.Should().Be("tenantless");
    }

    [Fact]
    public async Task SetScopeAsync_NotAMember_ButMayManageBelowTheTenant_Allowed()
    {
        // A Tenant Admin (or a holder of auth.scopes.manage-below) entering a project they are not in
        _scoped.GetAsync(_userId, new ScopeRef(Workspace.Id, _workspaceId), Arg.Any<CancellationToken>())
            .Returns(OperationResult<MembershipDto>.NotFound());
        _permissions.HasPermissionAtScopeAsync(
                _userId, GroundUp.Auth.Core.PermissionKeysAuth.ScopesManageBelow, new ScopeRef(Tenant.Id, _tenantId), Arg.Any<CancellationToken>())
            .Returns(true);

        var result = await _sut.SetScopeAsync(_userId, "workspace", _workspaceId, _authTime);

        result.Data.Should().Be("token");
    }

    [Fact]
    public async Task SetScopeAsync_NotAMember_ButHoldsARoleCountedThere_Allowed()
    {
        _scoped.GetAsync(_userId, new ScopeRef(Workspace.Id, _workspaceId), Arg.Any<CancellationToken>())
            .Returns(OperationResult<MembershipDto>.NotFound());
        GivenGrantAt(new ScopeRef(Workspace.Id, _workspaceId));

        (await _sut.SetScopeAsync(_userId, "workspace", _workspaceId, _authTime)).Data.Should().Be("token");
    }

    [Fact]
    public async Task SetScopeAsync_UnknownScope_Is404()
    {
        var result = await _sut.SetScopeAsync(_userId, "workspace", Guid.NewGuid(), _authTime);

        result.StatusCode.Should().Be(404);
    }

    [Fact]
    public async Task SetScopeAsync_ScopeOutsideAnyTenant_Is400()
    {
        var orphanId = Guid.NewGuid();
        _chains.GetChainAsync(new ScopeRef(Workspace.Id, orphanId), Arg.Any<CancellationToken>())
            .Returns(new ScopeChain([
                new ScopeNode(new ScopeRef(Workspace.Id, orphanId), "workspace", "Loose", new ScopeRef(System.Id, ScopeIds.System)),
                SystemNode()
            ]));

        var result = await _sut.SetScopeAsync(_userId, "workspace", orphanId, _authTime);

        result.StatusCode.Should().Be(400);
    }

    [Fact]
    public async Task SetScopeAsync_WorkspaceOfAnotherTenant_Is403()
    {
        var foreignId = Guid.NewGuid();
        _chains.GetChainAsync(new ScopeRef(Workspace.Id, foreignId), Arg.Any<CancellationToken>())
            .Returns(WorkspaceChain(foreignId, _otherTenantId));

        var result = await _sut.SetScopeAsync(_userId, "workspace", foreignId, _authTime);

        result.StatusCode.Should().Be(403);
        await _tokens.DidNotReceiveWithAnyArgs().GenerateTokenAsync(default, default, default);
    }

    [Fact]
    public async Task SetScopeAsync_InactiveMembership_Is403()
    {
        GivenScopedMember(new ScopeRef(Workspace.Id, _workspaceId), MembershipStatus.Inactive);

        var result = await _sut.SetScopeAsync(_userId, "workspace", _workspaceId, _authTime);

        result.StatusCode.Should().Be(403);
    }

    [Fact]
    public async Task SetScopeAsync_PastAbsoluteLifetime_Is401ReauthRequired()
    {
        var result = await _sut.SetScopeAsync(_userId, "workspace", _workspaceId, DateTimeOffset.UtcNow.AddDays(-2));

        result.StatusCode.Should().Be(401);
        result.ErrorCode.Should().Be(ErrorCodes.ReauthRequired);
    }

    [Fact]
    public async Task SetScopeAsync_TenantLevel_IsSetTenantWithoutScp()
    {
        var result = await _sut.SetScopeAsync(_userId, "tenant", _tenantId, _authTime);

        result.Success.Should().BeTrue();
        _issuedTenant.Should().Be(_tenantId);
        _issuedClaims.Should().NotContain(c => c.Type == "scp");
    }

    [Fact]
    public async Task SetScopeAsync_TenantLevelNotAMember_Is403()
    {
        var result = await _sut.SetScopeAsync(_userId, "tenant", _otherTenantId, _authTime);

        result.StatusCode.Should().Be(403);
    }

    // --- RefreshTokenAsync with scp ---

    [Fact]
    public async Task RefreshTokenAsync_ScopeStillUnderTheTenant_KeepsScp()
    {
        var result = await _sut.RefreshTokenAsync(_userId, _tenantId, _authTime, $"workspace:{_workspaceId}");

        result.Success.Should().BeTrue();
        _issuedClaims.Should().Contain(c => c.Type == "scp" && c.Value == $"workspace:{_workspaceId}");
    }

    [Fact]
    public async Task RefreshTokenAsync_ScopeGone_DropsScp()
    {
        var result = await _sut.RefreshTokenAsync(_userId, _tenantId, _authTime, $"workspace:{Guid.NewGuid()}");

        result.Success.Should().BeTrue();
        _issuedTenant.Should().Be(_tenantId);
        _issuedClaims.Should().NotContain(c => c.Type == "scp");
    }

    [Fact]
    public async Task RefreshTokenAsync_ScopeNowUnderAnotherTenant_DropsScp()
    {
        _chains.GetChainAsync(new ScopeRef(Workspace.Id, _workspaceId), Arg.Any<CancellationToken>())
            .Returns(WorkspaceChain(_workspaceId, _otherTenantId));

        await _sut.RefreshTokenAsync(_userId, _tenantId, _authTime, $"workspace:{_workspaceId}");

        _issuedClaims.Should().NotContain(c => c.Type == "scp");
    }

    [Theory]
    [InlineData("garbage")]
    [InlineData("tenant:0195a3c1-0000-7000-8000-000000000042")]
    public async Task RefreshTokenAsync_MalformedOrTenantClaim_DropsScp(string claim)
    {
        await _sut.RefreshTokenAsync(_userId, _tenantId, _authTime, claim);

        _issuedClaims.Should().NotContain(c => c.Type == "scp");
    }

    // --- ListSwitchableScopesAsync ---

    [Fact]
    public async Task ListSwitchableScopesAsync_MayManageBelowTheParent_ReturnsEveryChild()
    {
        _permissions.HasPermissionAtScopeAsync(
                _userId, GroundUp.Auth.Core.PermissionKeysAuth.ScopesManageBelow, new ScopeRef(Tenant.Id, _tenantId), Arg.Any<CancellationToken>())
            .Returns(true);
        var filter = new FilterParams { PageNumber = 1, PageSize = 10, SearchTerm = "case" };
        _workspaces.GetChildrenAsync("tenant", _tenantId, filter, Arg.Any<CancellationToken>())
            .Returns(ScopeNodePages.From([new ScopeNodeInfo(_workspaceId, "Case 1", "tenant", _tenantId)], 1, filter));

        var result = await _sut.ListSwitchableScopesAsync(_userId, "workspace", _tenantId, filter);

        result.Success.Should().BeTrue();
        result.Data!.Items.Should().Equal(new ScopeItemDto("workspace", _workspaceId, "Case 1"));
        result.Data.TotalRecords.Should().Be(1);
    }

    [Fact]
    public async Task ListSwitchableScopesAsync_PlainMember_OnlyTheChildrenTheyAreAMemberOf()
    {
        var otherId = Guid.NewGuid();
        _scoped.GetForUserAsync(_userId, Workspace.Id, Arg.Any<CancellationToken>())
            .Returns(OperationResult<List<MembershipDto>>.Ok([
                Membership(new ScopeRef(Workspace.Id, _workspaceId)),
                Membership(new ScopeRef(Workspace.Id, otherId), MembershipStatus.Inactive)
            ]));

        var result = await _sut.ListSwitchableScopesAsync(_userId, "workspace", _tenantId, new FilterParams { PageSize = 10 });

        result.Data!.Items.Should().Equal(new ScopeItemDto("workspace", _workspaceId, "Case 1"));
        result.Data.TotalRecords.Should().Be(1);
        await _workspaces.DidNotReceiveWithAnyArgs().GetChildrenAsync(default!, default, default!, default);
    }

    [Theory]
    [InlineData("tenant")]
    [InlineData("system")]
    public async Task ListSwitchableScopesAsync_TenantOrSystemLevel_Is400(string levelKey)
    {
        var result = await _sut.ListSwitchableScopesAsync(_userId, levelKey, _tenantId, new FilterParams());

        result.StatusCode.Should().Be(400);
    }

    [Fact]
    public async Task ListSwitchableScopesAsync_UnknownParent_Is404()
    {
        var result = await _sut.ListSwitchableScopesAsync(_userId, "workspace", Guid.NewGuid(), new FilterParams());

        result.StatusCode.Should().Be(404);
    }

    [Fact]
    public async Task ListSwitchableScopesAsync_NotAMemberOfTheParentTenant_Is403()
    {
        _scoped.GetAsync(_userId, new ScopeRef(Tenant.Id, _tenantId), Arg.Any<CancellationToken>())
            .Returns(OperationResult<MembershipDto>.NotFound());

        var result = await _sut.ListSwitchableScopesAsync(_userId, "workspace", _tenantId, new FilterParams());

        result.StatusCode.Should().Be(403);
        await _workspaces.DidNotReceiveWithAnyArgs().GetChildrenAsync(default!, default, default!, default);
    }

    // --- DescribeScopeAsync ---

    [Fact]
    public async Task DescribeScopeAsync_NoTenant_NotASystemMember_IsNull()
    {
        (await _sut.DescribeScopeAsync(_userId, null, $"workspace:{_workspaceId}")).Should().BeNull();
    }

    [Fact]
    public async Task DescribeScopeAsync_NoTenant_SystemAdmin_IsSystem()
    {
        _permissions.IsSystemAdminAsync(_userId, Arg.Any<CancellationToken>()).Returns(true);

        var scope = await _sut.DescribeScopeAsync(_userId, null, null);

        scope.Should().Be(new SessionScopeDto("system", ScopeIds.System, "System", []));
    }

    [Fact]
    public async Task DescribeScopeAsync_ScpUnderTheTenant_IsTheWorkspaceWithItsChain()
    {
        var scope = await _sut.DescribeScopeAsync(_userId, _tenantId, $"workspace:{_workspaceId}");

        scope.Should().NotBeNull();
        scope!.LevelKey.Should().Be("workspace");
        scope.ScopeId.Should().Be(_workspaceId);
        scope.Name.Should().Be("Case 1");
        scope.Chain.Should().Equal(
            new ScopeItemDto("tenant", _tenantId, "Acme"),
            new ScopeItemDto("system", ScopeIds.System, "System"));
    }

    [Fact]
    public async Task DescribeScopeAsync_NoScp_IsTheTenant()
    {
        var scope = await _sut.DescribeScopeAsync(_userId, _tenantId, null);

        scope.Should().NotBeNull();
        scope!.LevelKey.Should().Be("tenant");
        scope.ScopeId.Should().Be(_tenantId);
        scope.Name.Should().Be("Acme");
        scope.Chain.Should().Equal(new ScopeItemDto("system", ScopeIds.System, "System"));
    }

    [Fact]
    public async Task DescribeScopeAsync_ScpOfAnotherTenant_IsTheTokensTenant()
    {
        var foreignId = Guid.NewGuid();
        _chains.GetChainAsync(new ScopeRef(Workspace.Id, foreignId), Arg.Any<CancellationToken>())
            .Returns(WorkspaceChain(foreignId, _otherTenantId));

        var scope = await _sut.DescribeScopeAsync(_userId, _tenantId, $"workspace:{foreignId}");

        scope!.LevelKey.Should().Be("tenant");
        scope.ScopeId.Should().Be(_tenantId);
    }

    [Fact]
    public async Task DescribeScopeAsync_UnknownTenant_IsNull()
    {
        (await _sut.DescribeScopeAsync(_userId, Guid.NewGuid(), null)).Should().BeNull();
    }

    // --- SetTenantAsync without a membership (design §6) ---

    [Fact]
    public async Task SetTenantAsync_ChildTenantOfTheirAdmin_WithoutMembership_Allowed()
    {
        // The parent tenant's role counts in the child tenant
        _chains.GetChainAsync(new ScopeRef(Tenant.Id, _otherTenantId), Arg.Any<CancellationToken>())
            .Returns(TenantChain(_otherTenantId));
        GivenGrantAt(new ScopeRef(Tenant.Id, _otherTenantId));

        var result = await _sut.SetTenantAsync(_userId, _otherTenantId, _authTime);

        result.Success.Should().BeTrue(result.Message);
        _issuedTenant.Should().Be(_otherTenantId);
    }

    [Fact]
    public async Task SetTenantAsync_SystemAdminWithoutAnyMembership_Allowed()
    {
        GivenMemberships();
        _permissions.IsSystemAdminAsync(_userId, Arg.Any<CancellationToken>()).Returns(true);
        _chains.GetChainAsync(new ScopeRef(Tenant.Id, _otherTenantId), Arg.Any<CancellationToken>())
            .Returns(TenantChain(_otherTenantId));

        (await _sut.SetTenantAsync(_userId, _otherTenantId, _authTime)).Success.Should().BeTrue();
    }

    [Fact]
    public async Task RefreshTokenAsync_SystemAdminWithoutMembership_Allowed()
    {
        GivenMemberships();
        _permissions.IsSystemAdminAsync(_userId, Arg.Any<CancellationToken>()).Returns(true);

        (await _sut.RefreshTokenAsync(_userId, _tenantId, _authTime)).Success.Should().BeTrue();
    }

    // --- Helpers ---

    private void GivenScopedMember(ScopeRef scope, MembershipStatus status = MembershipStatus.Active)
        => _scoped.GetAsync(_userId, scope, Arg.Any<CancellationToken>())
            .Returns(OperationResult<MembershipDto>.Ok(Membership(scope, status)));

    private MembershipDto Membership(ScopeRef scope, MembershipStatus status = MembershipStatus.Active)
        => new(Guid.NewGuid(), _userId, scope.LevelId, scope.ScopeId, null, null, status);

    /// <summary>The user holds an ordinary role counted at the scope.</summary>
    private void GivenGrantAt(ScopeRef scope)
        => _permissions.GetEffectivePermissionsAsync(_userId, scope, Arg.Any<CancellationToken>())
            .Returns(new EffectivePermissionsReport(false, null, [scope], new EffectivePermissions(
                false, new HashSet<string>(), new HashSet<string>(), new HashSet<Guid>(),
                [new ScopedGrantDto(scope.LevelId, scope.ScopeId, Guid.NewGuid(), "Editor", false, scope.LevelId, null, null, null, null)])));

    private void GivenMemberships(params UserTenantDto[] memberships)
        => _memberships.GetAllMembershipsForUserAsync(_userId, Arg.Any<CancellationToken>())
            .Returns(OperationResult<List<UserTenantDto>>.Ok(memberships.ToList()));

    private static ScopeNode SystemNode()
        => new(new ScopeRef(System.Id, ScopeIds.System), "system", "System", null);

    private static ScopeNode TenantNode(Guid tenantId)
        => new(new ScopeRef(Tenant.Id, tenantId), "tenant", "Acme", new ScopeRef(System.Id, ScopeIds.System));

    private static ScopeChain TenantChain(Guid tenantId) => new([TenantNode(tenantId), SystemNode()]);

    private static ScopeChain WorkspaceChain(Guid workspaceId, Guid tenantId) => new([
        new ScopeNode(new ScopeRef(Workspace.Id, workspaceId), "workspace", "Case 1", new ScopeRef(Tenant.Id, tenantId)),
        TenantNode(tenantId),
        SystemNode()
    ]);
}
