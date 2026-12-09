using FluentAssertions;
using GroundUp.Auth.Core;
using GroundUp.Auth.Core.Abstractions;
using GroundUp.Auth.Core.Dtos;
using GroundUp.Auth.Core.Enums;
using GroundUp.Auth.Data.Abstractions;
using GroundUp.Auth.Services;
using GroundUp.Auth.Services.Membership;
using GroundUp.Auth.Services.Roles;
using GroundUp.Core.Abstractions;
using GroundUp.Core.Results;
using GroundUp.Core.Scopes;
using GroundUp.Events;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using GroundUp.Tests.Unit.Auth.TestHelpers;
using NSubstitute;

namespace GroundUp.Tests.Unit.Auth.Roles;

/// <summary>
/// GU-68 Requirements 3 and 4, GU-105 task 8: the single role writer. Uses the real grant policy,
/// guard and access revoker over substituted repositories. The current scope is the tenant unless a
/// test moves it to System.
/// </summary>
public sealed class UserRoleServiceTests
{
    private static readonly Guid TenantId = Guid.NewGuid();
    private static readonly Guid CallerId = Guid.NewGuid();
    private static readonly Guid TargetId = Guid.NewGuid();

    private static readonly RoleDto Editor = new(Guid.NewGuid(), "Editor", null, RoleType.Application, TenantId, false);
    private static readonly RoleDto TenantAdmin = new(Guid.NewGuid(), AuthRoleNames.TenantAdmin, null, RoleType.Application, TenantId, true);
    private static readonly RoleDto SuperAdmin = new(Guid.NewGuid(), AuthRoleNames.SystemAdmin, null, RoleType.System, AuthRoleNames.SystemTenantId, true);

    private readonly ICurrentUser _currentUser = Substitute.For<ICurrentUser>();
    private readonly ICurrentScope _currentScope = Substitute.For<ICurrentScope>();
    private readonly IUserRoleRepository _userRoles = Substitute.For<IUserRoleRepository>();
    private readonly IMembershipRepository _memberships = Substitute.For<IMembershipRepository>();
    private readonly IRoleRepository _roles = Substitute.For<IRoleRepository>();
    private readonly IPermissionService _permissions = Substitute.For<IPermissionService>();
    private readonly ITokenRevocationStore _store = Substitute.For<ITokenRevocationStore>();
    private readonly IMemoryCache _cache = new MemoryCache(new MemoryCacheOptions());
    private readonly IEventBus _eventBus = Substitute.For<IEventBus>();
    private readonly UserRoleService _sut;

    public UserRoleServiceTests()
    {
        _currentUser.UserId.Returns(CallerId);
        GivenCurrentScope(PermissionServiceKit.Tenant(TenantId));

        foreach (var role in new[] { Editor, TenantAdmin, SuperAdmin })
        {
            _roles.FindByIdAnyTenantAsync(role.Id, Arg.Any<CancellationToken>()).Returns(OperationResult<RoleDto>.Ok(role));
            _roles.FindByIdAnyTenantAsync(role.Id, Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(OperationResult<RoleDto>.Ok(role));
        }

        _roles.FindByIdAnyTenantAsync(Arg.Is<Guid>(id => id != Editor.Id && id != TenantAdmin.Id && id != SuperAdmin.Id), Arg.Any<CancellationToken>())
            .Returns(OperationResult<RoleDto>.NotFound());
        _roles.FindByIdAnyTenantAsync(Arg.Is<Guid>(id => id != Editor.Id && id != TenantAdmin.Id && id != SuperAdmin.Id), Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(OperationResult<RoleDto>.NotFound());

        // The caller is Tenant Admin of the tenant by default
        ScopeStubs.GivenAdminAt(_userRoles, CallerId, TenantId);
        _userRoles.GetTenantAdminHoldersAsync(TenantId, Arg.Any<CancellationToken>())
            .Returns(OperationResult<List<UserRoleDto>>.Ok([Row(CallerId, TenantAdmin)]));

        GivenMembership(TargetId, TenantId, MembershipStatus.Active);
        GivenAssignments(TargetId, Editor);
        _userRoles.AddAtAsync(Arg.Any<UserRoleDto>(), Arg.Any<ScopeRef>(), Arg.Any<CancellationToken>())
            .Returns(ci => OperationResult<UserRoleDto>.Ok(ci.ArgAt<UserRoleDto>(0) with { Id = Guid.NewGuid() }, statusCode: 201));

        _sut = new UserRoleService(
            _currentUser, _currentScope, ScopeStubs.Registry(), _userRoles, _memberships, _roles,
            new RoleGrantPolicy(_userRoles, RoleRepositoryStubs.WithoutGrants(_roles).WithScopedRoles(Editor, TenantAdmin, SuperAdmin), _permissions, ScopeStubs.Chains(), ScopeStubs.Registry(), []),
            new LastAdminGuard(_userRoles),
            new ScopeAccessRevoker(_store, _cache, NullLogger<ScopeAccessRevoker>.Instance, _eventBus),
            NullLogger<UserRoleService>.Instance);
    }

    // ── Assign ────────────────────────────────────────────────────

    [Fact]
    public async Task AssignRoleAsync_NoUser_Unauthorized()
    {
        _currentUser.UserId.Returns(Guid.Empty);

        (await _sut.AssignRoleAsync(TargetId, Editor.Id)).StatusCode.Should().Be(401);
    }

    [Fact]
    public async Task AssignRoleAsync_UnknownRole_NotFound()
        => (await _sut.AssignRoleAsync(TargetId, Guid.NewGuid())).StatusCode.Should().Be(404);

    [Fact]
    public async Task AssignRoleAsync_RoleOfAnotherTenant_NotFound()
    {
        var foreign = Editor with { Id = Guid.NewGuid(), TenantId = Guid.NewGuid() };
        _roles.FindByIdAnyTenantAsync(foreign.Id, Arg.Any<CancellationToken>()).Returns(OperationResult<RoleDto>.Ok(foreign));
        _roles.FindByIdAnyTenantAsync(foreign.Id, Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(OperationResult<RoleDto>.Ok(foreign));

        (await _sut.AssignRoleAsync(TargetId, foreign.Id)).StatusCode.Should().Be(404);
    }

    [Fact]
    public async Task AssignRoleAsync_NoCurrentScope_NotFound()
    {
        GivenCurrentScope(null);

        (await _sut.AssignRoleAsync(TargetId, Editor.Id)).StatusCode.Should().Be(404);
    }

    [Fact]
    public async Task AssignRoleAsync_TenantRoleAtSystem_NotAssignableHere()
    {
        // Tenantless session: the current scope is System, where a tenant role cannot be assigned
        GivenCurrentScope(PermissionServiceKit.SystemScope);
        GivenSuperAdminCaller();
        var systemOwned = Editor with { Id = Guid.NewGuid(), TenantId = ScopeIds.System };
        _roles.FindByIdAnyTenantAsync(systemOwned.Id, Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(OperationResult<RoleDto>.Ok(systemOwned));
        _roles.WithScopedRoles(Editor, TenantAdmin, SuperAdmin, systemOwned);

        var result = await _sut.AssignRoleAsync(TargetId, systemOwned.Id);

        result.StatusCode.Should().Be(400);
        result.ErrorCode.Should().Be(AuthErrorCodes.RoleNotAssignableHere);
    }

    [Theory]
    [InlineData(MembershipStatus.Inactive)]
    [InlineData(MembershipStatus.Pending)]
    [InlineData(null)]
    public async Task AssignRoleAsync_TargetNotAnActiveMember_NotAMemberAndNothingSaved(MembershipStatus? status)
    {
        if (status is null)
        {
            GivenNoMembership(TargetId);
        }
        else
        {
            GivenMembership(TargetId, TenantId, status.Value);
        }

        var result = await _sut.AssignRoleAsync(TargetId, Editor.Id);

        result.StatusCode.Should().Be(409);
        result.ErrorCode.Should().Be(AuthErrorCodes.NotAMember);
        await _userRoles.DidNotReceiveWithAnyArgs().AddAtAsync(default!, default, default);
        await _memberships.DidNotReceiveWithAnyArgs().AddAsync(default!, default);
    }

    [Fact]
    public async Task AssignRoleAsync_ActiveMember_GrantsTheRoleAtTheScope()
    {
        var result = await _sut.AssignRoleAsync(TargetId, Editor.Id);

        result.StatusCode.Should().Be(201);
        await _userRoles.Received(1).AddAtAsync(
            Arg.Is<UserRoleDto>(r => r.UserId == TargetId && r.RoleId == Editor.Id && r.Source == RoleAssignmentSource.Manual),
            PermissionServiceKit.Tenant(TenantId),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AssignRoleAsync_RulesRefuse_ForbiddenAndNothingSaved()
    {
        // The caller is a plain member: no admin role, no auth.roles.assign
        _userRoles.GetScopedGrantsAsync(CallerId, Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(OperationResult<List<ScopedGrantDto>>.Ok([]));

        var result = await _sut.AssignRoleAsync(TargetId, Editor.Id);

        result.StatusCode.Should().Be(403);
        await _userRoles.DidNotReceiveWithAnyArgs().AddAtAsync(default!, default, default);
    }

    [Fact]
    public async Task AssignRoleAsync_NewAssignment_PublishesEventForTheTargetAndEvictsTheCache()
    {
        _cache.Set(PermissionCacheKeys.For(TargetId, TenantId), new HashSet<string>());

        var result = await _sut.AssignRoleAsync(TargetId, Editor.Id);

        result.StatusCode.Should().Be(201);
        await _eventBus.Received(1).PublishAsync(
            Arg.Is<EntityCreatedEvent<UserRoleDto>>(e => e.UserId == TargetId && e.TenantId == TenantId && e.Entity.RoleId == Editor.Id),
            Arg.Any<CancellationToken>());
        _cache.TryGetValue(PermissionCacheKeys.For(TargetId, TenantId), out _).Should().BeFalse();
        await _store.DidNotReceiveWithAnyArgs().RevokeTenantAccessAsync(default, default, default);
    }

    [Fact]
    public async Task AssignRoleAsync_AlreadyHeldFromThisSource_NoChange()
    {
        GivenAssignments(TargetId, Editor, Row(TargetId, Editor, RoleAssignmentSource.Manual));

        var result = await _sut.AssignRoleAsync(TargetId, Editor.Id);

        result.StatusCode.Should().Be(200);
        await _userRoles.DidNotReceiveWithAnyArgs().AddAtAsync(default!, default, default);
        await _eventBus.DidNotReceiveWithAnyArgs().PublishAsync<EntityCreatedEvent<UserRoleDto>>(default!, default);
    }

    [Fact]
    public async Task AssignRoleAsync_HeldFromAnotherSourceOnly_AddsAManualRow()
    {
        GivenAssignments(TargetId, Editor, Row(TargetId, Editor, RoleAssignmentSource.Invitation));

        var result = await _sut.AssignRoleAsync(TargetId, Editor.Id);

        result.StatusCode.Should().Be(201);
    }

    [Fact]
    public async Task AssignRoleAsync_ConcurrentInsertWins_ReportsTheExistingRow()
    {
        var existing = Row(TargetId, Editor, RoleAssignmentSource.Manual);
        _userRoles.GetAssignmentsAsync(TargetId, Editor.Id, TenantId, Arg.Any<CancellationToken>())
            .Returns(OperationResult<List<UserRoleDto>>.Ok([]), OperationResult<List<UserRoleDto>>.Ok([existing]));
        _userRoles.AddAtAsync(Arg.Any<UserRoleDto>(), Arg.Any<ScopeRef>(), Arg.Any<CancellationToken>())
            .Returns(OperationResult<UserRoleDto>.Fail("exists", 409));

        var result = await _sut.AssignRoleAsync(TargetId, Editor.Id);

        result.Success.Should().BeTrue();
        result.Data!.Id.Should().Be(existing.Id);
        await _eventBus.DidNotReceiveWithAnyArgs().PublishAsync<EntityCreatedEvent<UserRoleDto>>(default!, default);
    }

    [Fact]
    public async Task AssignRoleAsync_SystemAdminAtSystemToASystemMember_Granted()
    {
        GivenCurrentScope(PermissionServiceKit.SystemScope);
        GivenSuperAdminCaller();
        GivenMembership(TargetId, ScopeIds.System, MembershipStatus.Active);
        GivenAssignments(TargetId, SuperAdmin);

        var result = await _sut.AssignRoleAsync(TargetId, SuperAdmin.Id);

        result.StatusCode.Should().Be(201);
        await _userRoles.Received(1).AddAtAsync(
            Arg.Is<UserRoleDto>(r => r.RoleId == SuperAdmin.Id), PermissionServiceKit.SystemScope, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AssignRoleAsync_SystemAdminToSomeoneWithoutASystemMembership_NotAMemberAndNoMembershipCreated()
    {
        // GU-105 D16: the System membership is granted explicitly, never by giving the role
        GivenCurrentScope(PermissionServiceKit.SystemScope);
        GivenSuperAdminCaller();
        GivenNoMembership(TargetId);

        var result = await _sut.AssignRoleAsync(TargetId, SuperAdmin.Id);

        result.ErrorCode.Should().Be(AuthErrorCodes.NotAMember);
        await _memberships.DidNotReceiveWithAnyArgs().AddAsync(default!, default);
    }

    [Fact]
    public async Task AssignRoleAsync_SystemAdminRoleAtATenant_NotFound()
    {
        // The System Admin role is assignable at System only, so a tenant does not see it
        var result = await _sut.AssignRoleAsync(TargetId, SuperAdmin.Id);

        result.StatusCode.Should().Be(404);
    }

    [Fact]
    public async Task AssignRoleAsync_SystemAdminRoleByATenantAdminAtSystem_Forbidden()
    {
        GivenCurrentScope(PermissionServiceKit.SystemScope);

        var result = await _sut.AssignRoleAsync(TargetId, SuperAdmin.Id);

        result.StatusCode.Should().Be(403);
    }

    // ── Remove ────────────────────────────────────────────────────

    [Fact]
    public async Task RemoveRoleAsync_RemovesEverySource_PublishesPerRowAndRevokes()
    {
        var rows = new List<UserRoleDto>
        {
            Row(TargetId, Editor, RoleAssignmentSource.Manual),
            Row(TargetId, Editor, RoleAssignmentSource.Invitation)
        };
        _userRoles.RemoveAssignmentsAsync(TargetId, Editor.Id, TenantId, null, Arg.Any<CancellationToken>())
            .Returns(OperationResult<List<UserRoleDto>>.Ok(rows));
        _cache.Set(PermissionCacheKeys.For(TargetId, TenantId), new HashSet<string>());

        var result = await _sut.RemoveRoleAsync(TargetId, Editor.Id);

        result.Success.Should().BeTrue();
        await _eventBus.Received(2).PublishAsync(
            Arg.Is<EntityDeletedEvent<UserRoleDto>>(e => e.UserId == TargetId && e.TenantId == TenantId),
            Arg.Any<CancellationToken>());
        await _store.Received(1).RevokeTenantAccessAsync(TargetId, TenantId, Arg.Any<CancellationToken>());
        _cache.TryGetValue(PermissionCacheKeys.For(TargetId, TenantId), out _).Should().BeFalse();
    }

    [Fact]
    public async Task RemoveRoleAsync_NothingHeld_NoChangeAndNoRevocation()
    {
        _userRoles.RemoveAssignmentsAsync(TargetId, Editor.Id, TenantId, null, Arg.Any<CancellationToken>())
            .Returns(OperationResult<List<UserRoleDto>>.Ok([]));

        var result = await _sut.RemoveRoleAsync(TargetId, Editor.Id);

        result.Success.Should().BeTrue();
        await _store.DidNotReceiveWithAnyArgs().RevokeTenantAccessAsync(default, default, default);
    }

    [Fact]
    public async Task RemoveRoleAsync_LastTenantAdmin_ConflictAndNothingRemoved()
    {
        // A System Admin removing the tenant's only Tenant Admin
        GivenSuperAdminCaller();
        _userRoles.GetTenantAdminHoldersAsync(TenantId, Arg.Any<CancellationToken>())
            .Returns(OperationResult<List<UserRoleDto>>.Ok([Row(TargetId, TenantAdmin)]));

        var result = await _sut.RemoveRoleAsync(TargetId, TenantAdmin.Id);

        result.StatusCode.Should().Be(409);
        result.ErrorCode.Should().Be(AuthErrorCodes.LastAdmin);
        await _userRoles.DidNotReceiveWithAnyArgs().RemoveAssignmentsAsync(default, default, default, default, default);
    }

    [Fact]
    public async Task RemoveRoleAsync_LastSuperAdminRemovingThemself_Conflict()
    {
        GivenCurrentScope(PermissionServiceKit.SystemScope);
        GivenSuperAdminCaller();
        _userRoles.GetActiveHolderIdsAsync(SuperAdmin.Id, Arg.Any<CancellationToken>())
            .Returns(OperationResult<List<Guid>>.Ok([CallerId]));

        var result = await _sut.RemoveRoleAsync(CallerId, SuperAdmin.Id);

        result.ErrorCode.Should().Be(AuthErrorCodes.LastSuperAdmin);
        await _userRoles.DidNotReceiveWithAnyArgs().RemoveAssignmentsAsync(default, default, default, default, default);
    }

    [Fact]
    public async Task RemoveRoleAsync_RulesRefuse_Forbidden()
    {
        // A Tenant Admin cannot remove System Admin (at System, where it is assigned)
        GivenCurrentScope(PermissionServiceKit.SystemScope);

        var result = await _sut.RemoveRoleAsync(TargetId, SuperAdmin.Id);

        result.StatusCode.Should().Be(403);
    }

    // ── System path ───────────────────────────────────────────────

    [Fact]
    public async Task GrantAsync_SkipsCallerRules_AndKeepsTheSource()
    {
        // Even with no signed-in user (sign-in callback, provisioning)
        _currentUser.UserId.Returns(Guid.Empty);

        var result = await ((IRoleGrantWriter)_sut).GrantAsync(TargetId, Editor.Id, TenantId, RoleAssignmentSource.JoinLink);

        result.Success.Should().BeTrue();
        result.Data!.Created.Should().BeTrue();
        result.Data.Assignment.Source.Should().Be(RoleAssignmentSource.JoinLink);
        await _eventBus.Received(1).PublishAsync(Arg.Any<EntityCreatedEvent<UserRoleDto>>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task GrantAsync_PendingMember_GrantsTheRole()
    {
        // An invitation gives its role when it is sent; it counts once the invitation is accepted
        GivenMembership(TargetId, TenantId, MembershipStatus.Pending);

        var result = await ((IRoleGrantWriter)_sut).GrantAsync(TargetId, Editor.Id, TenantId, RoleAssignmentSource.Invitation);

        result.StatusCode.Should().Be(200);
        result.Data!.Created.Should().BeTrue();
    }

    [Theory]
    [InlineData(MembershipStatus.Inactive)]
    [InlineData(null)]
    public async Task GrantAsync_NoActiveOrPendingMembership_NotAMemberAndNoMembershipCreated(MembershipStatus? status)
    {
        if (status is null)
        {
            GivenNoMembership(TargetId);
        }
        else
        {
            GivenMembership(TargetId, TenantId, status.Value);
        }

        var result = await ((IRoleGrantWriter)_sut).GrantAsync(TargetId, Editor.Id, TenantId, RoleAssignmentSource.DefaultRole);

        result.ErrorCode.Should().Be(AuthErrorCodes.NotAMember);
        await _memberships.DidNotReceiveWithAnyArgs().AddAsync(default!, default);
    }

    [Fact]
    public async Task GrantAsync_Deferred_PublishesOnlyWhenAsked()
    {
        IRoleGrantWriter writer = _sut;

        var result = await writer.GrantAsync(TargetId, Editor.Id, TenantId, RoleAssignmentSource.Provisioning, deferEvents: true);
        await _eventBus.DidNotReceiveWithAnyArgs().PublishAsync<EntityCreatedEvent<UserRoleDto>>(default!, default);

        await writer.PublishGrantedAsync(result.Data!);
        await _eventBus.Received(1).PublishAsync(Arg.Any<EntityCreatedEvent<UserRoleDto>>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task GrantAsync_RoleOfAnotherTenant_NotFound()
    {
        var result = await ((IRoleGrantWriter)_sut).GrantAsync(TargetId, Editor.Id, Guid.NewGuid(), RoleAssignmentSource.DefaultRole);

        result.StatusCode.Should().Be(404);
    }

    [Fact]
    public async Task RemoveBySourceAsync_RemovesOnlyThatSource()
    {
        var invitationRow = Row(TargetId, Editor, RoleAssignmentSource.Invitation);
        _userRoles.RemoveAssignmentsAsync(TargetId, null, TenantId, RoleAssignmentSource.Invitation, Arg.Any<CancellationToken>())
            .Returns(OperationResult<List<UserRoleDto>>.Ok([invitationRow]));

        var result = await ((IRoleGrantWriter)_sut).RemoveBySourceAsync(TargetId, TenantId, RoleAssignmentSource.Invitation);

        result.Success.Should().BeTrue();
        await _userRoles.Received(1).RemoveAssignmentsAsync(TargetId, null, TenantId, RoleAssignmentSource.Invitation, Arg.Any<CancellationToken>());
        await _eventBus.Received(1).PublishAsync(Arg.Is<EntityDeletedEvent<UserRoleDto>>(e => e.EntityId == invitationRow.Id), Arg.Any<CancellationToken>());
    }

    // ── CanGrantRoleAsync ─────────────────────────────────────────

    [Fact]
    public async Task CanGrantRoleAsync_ReflectsTheRules()
    {
        (await _sut.CanGrantRoleAsync(Editor.Id)).Data.Should().BeTrue();
        (await _sut.CanGrantRoleAsync(SuperAdmin.Id)).Data.Should().BeFalse();
    }

    // ── Helpers ───────────────────────────────────────────────────

    private static UserRoleDto Row(Guid userId, RoleDto role, RoleAssignmentSource source = RoleAssignmentSource.Manual)
        => new(Guid.NewGuid(), userId, role.Id, role.TenantId, role.Name, source);

    private void GivenCurrentScope(ScopeRef? scope) => _currentScope.GetAsync(Arg.Any<CancellationToken>()).Returns(scope);

    private void GivenMembership(Guid userId, Guid scopeId, MembershipStatus status)
        => _memberships.GetAsync(userId, Arg.Is<ScopeRef>(s => s.ScopeId == scopeId), Arg.Any<CancellationToken>())
            .Returns(OperationResult<MembershipDto>.Ok(new MembershipDto(Guid.NewGuid(), userId, Guid.NewGuid(), scopeId, null, "ext", status)));

    private void GivenNoMembership(Guid userId)
        => _memberships.GetAsync(userId, Arg.Any<ScopeRef>(), Arg.Any<CancellationToken>())
            .Returns(OperationResult<MembershipDto>.NotFound());

    private void GivenAssignments(Guid userId, RoleDto role, params UserRoleDto[] rows)
        => _userRoles.GetAssignmentsAsync(userId, role.Id, role.TenantId, Arg.Any<CancellationToken>())
            .Returns(OperationResult<List<UserRoleDto>>.Ok(rows.ToList()));

    private void GivenSuperAdminCaller()
        => _permissions.IsSystemAdminAsync(CallerId, Arg.Any<CancellationToken>()).Returns(true);
}
