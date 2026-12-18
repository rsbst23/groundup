using System.Reflection;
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
using GroundUp.Core.Attributes;
using GroundUp.Core.Dtos.Scopes;
using GroundUp.Core.Models;
using GroundUp.Core.Results;
using GroundUp.Core.Scopes;
using GroundUp.Data.Abstractions;
using GroundUp.Tests.Unit.Auth.TestHelpers;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace GroundUp.Tests.Unit.Auth.Services;

/// <summary>
/// GU-68 Requirement 5.1-5.2 and GU-105 design §5.4: members of the current scope. Reads are enforced
/// by the authorization proxy (attributes checked below); these tests cover adding (the level's membership rule, no
/// direct add under System), removing (per-role rules, last-admin guard, cascade) and where the
/// right to manage members may be held.
/// </summary>
public sealed class MemberManagementServiceTests
{
    private static readonly Guid TenantId = Guid.NewGuid();
    private static readonly Guid ChildId = Guid.NewGuid();
    private static readonly Guid CallerId = Guid.NewGuid();
    private static readonly Guid MemberId = Guid.NewGuid();
    private static readonly RoleDto Editor = new(Guid.NewGuid(), "Editor", null, RoleType.Application, TenantId, false);
    private static readonly RoleDto TenantAdmin = new(Guid.NewGuid(), AuthRoleNames.TenantAdmin, null, RoleType.Application, TenantId, true);

    private readonly ICurrentUser _currentUser = Substitute.For<ICurrentUser>();
    private readonly ICurrentScope _currentScope = Substitute.For<ICurrentScope>();
    private readonly IUserTenantRepository _userTenants = Substitute.For<IUserTenantRepository>();
    private readonly IMembershipRepository _memberships = Substitute.For<IMembershipRepository>();
    private readonly IUserRoleRepository _userRoles = Substitute.For<IUserRoleRepository>();
    private readonly IRoleRepository _roles = Substitute.For<IRoleRepository>();
    private readonly IUserRepository _users = Substitute.For<IUserRepository>();
    private readonly IInvitationRepository _invitations = Substitute.For<IInvitationRepository>();
    private readonly IPermissionService _permissions = Substitute.For<IPermissionService>();
    private readonly IUnitOfWork _unitOfWork = Substitute.For<IUnitOfWork>();
    private readonly ITokenRevocationStore _store = Substitute.For<ITokenRevocationStore>();
    private readonly MembershipDto _membership = new(Guid.NewGuid(), MemberId, PermissionServiceKit.TenantLevelId, TenantId, null, "ext", MembershipStatus.Active);
    private readonly IScopeLevelRegistry _registry = ScopeStubs.Registry();
    private readonly IUserRoleService _userRoleService = Substitute.For<IUserRoleService>();
    private readonly List<MembershipDto> _known = [];
    private readonly MemberManagementService _sut;

    public MemberManagementServiceTests()
    {
        _currentUser.UserId.Returns(CallerId);
        GivenCurrentScope(PermissionServiceKit.Tenant(TenantId));
        _roles.WithScopedRoles(Editor, TenantAdmin);

        // The caller holds auth.roles.assign and auth.members.manage here, but is not an admin
        ScopeStubs.GivenAssignRight(_permissions, CallerId);
        GivenMembersManage(scopeId: null);

        _userRoles.GetTenantAdminHoldersAsync(TenantId, Arg.Any<CancellationToken>())
            .Returns(OperationResult<List<UserRoleDto>>.Ok([Row(Guid.NewGuid(), TenantAdmin), Row(Guid.NewGuid(), TenantAdmin)]));
        _memberships.GetAsync(Arg.Any<Guid>(), Arg.Any<ScopeRef>(), Arg.Any<CancellationToken>())
            .Returns(OperationResult<MembershipDto>.NotFound());
        _memberships.GetForUserAsync(MemberId, Arg.Any<Guid?>(), Arg.Any<CancellationToken>())
            .Returns(_ => OperationResult<List<MembershipDto>>.Ok(_known.Where(m => m.UserId == MemberId).ToList()));
        _memberships.SetParentAsync(Arg.Any<Guid>(), Arg.Any<Guid?>(), Arg.Any<CancellationToken>()).Returns(OperationResult.Ok());
        GivenMembership(_membership);
        GivenRoles(TenantId, Row(MemberId, Editor));
        _memberships.SetStatusAsync(Arg.Any<Guid>(), Arg.Any<MembershipStatus>(), Arg.Any<CancellationToken>()).Returns(OperationResult.Ok());
        _memberships.AddAsync(Arg.Any<MembershipDto>(), Arg.Any<CancellationToken>())
            .Returns(call => OperationResult<MembershipDto>.Ok(call.Arg<MembershipDto>() with { Id = Guid.NewGuid() }, statusCode: 201));
        _userRoles.RemoveAssignmentsAsync(MemberId, null, Arg.Any<Guid>(), null, Arg.Any<CancellationToken>())
            .Returns(call => OperationResult<List<UserRoleDto>>.Ok([new UserRoleDto(Guid.NewGuid(), MemberId, Editor.Id, call.ArgAt<Guid>(2), Editor.Name)]));
        _unitOfWork.ExecuteInTransactionAsync(Arg.Any<Func<CancellationToken, Task>>(), Arg.Any<CancellationToken>())
            .Returns(async call => { await call.Arg<Func<CancellationToken, Task>>()(CancellationToken.None); return OperationResult.Ok(); });

        _invitations.RevokePendingForUserAsync(TenantId, MemberId, CallerId, Arg.Any<CancellationToken>())
            .Returns(OperationResult<List<Guid>>.Ok([Guid.NewGuid()]));

        var chains = ScopeStubs.Chains(new Dictionary<Guid, Guid> { [ChildId] = TenantId });
        var revoker = new ScopeAccessRevoker(_store, new MemoryCache(new MemoryCacheOptions()), NullLogger<ScopeAccessRevoker>.Instance);
        _sut = new MemberManagementService(
            _currentUser, _currentScope, chains, _registry, _userTenants, _memberships, _userRoles, _roles, _users, _invitations,
            new RoleGrantPolicy(_userRoles, RoleRepositoryStubs.WithoutGrants(_roles), _permissions, chains, _registry, []),
            new LastAdminGuard(_userRoles),
            new MembershipCascade(_memberships, _userRoles, _unitOfWork, revoker, chains, _registry),
            revoker, _unitOfWork, _permissions, NullLogger<MemberManagementService>.Instance, userRoleService: _userRoleService);
    }

    // ── Reads ─────────────────────────────────────────────────────

    [Fact]
    public async Task ListMembersAsync_NoCurrentScope_NotFound()
    {
        GivenCurrentScope(null);

        (await _sut.ListMembersAsync(new FilterParams())).StatusCode.Should().Be(404);
    }

    [Fact]
    public async Task ListMembersAsync_ReadsTheCurrentScope()
    {
        var page = new PaginatedData<TenantMemberDto> { Items = [], PageNumber = 1, PageSize = 10, TotalRecords = 0 };
        _userTenants.GetMembersAsync(TenantId, Arg.Any<FilterParams>(), Arg.Any<CancellationToken>())
            .Returns(OperationResult<PaginatedData<TenantMemberDto>>.Ok(page));

        (await _sut.ListMembersAsync(new FilterParams())).Data.Should().BeSameAs(page);
    }

    [Fact]
    public async Task ListRoleMembersAsync_RoleNotVisibleHere_NotFound()
    {
        var foreign = new RoleDto(Guid.NewGuid(), "Other", null, RoleType.Application, Guid.NewGuid(), false);
        _roles.WithScopedRoles(Editor, TenantAdmin, foreign);

        var result = await _sut.ListRoleMembersAsync(foreign.Id, new FilterParams());

        result.StatusCode.Should().Be(404);
        await _userTenants.DidNotReceiveWithAnyArgs().GetRoleMembersAsync(default, default, default!, default);
    }

    [Fact]
    public async Task ListRoleMembersAsync_RoleOwnedAbove_ReadsItsHoldersHere()
    {
        // G9: a child tenant lists the holders of its parent's role at the child
        GivenCurrentScope(PermissionServiceKit.Tenant(ChildId));
        var page = new PaginatedData<TenantMemberDto> { Items = [], PageNumber = 1, PageSize = 10, TotalRecords = 0 };
        _userTenants.GetRoleMembersAsync(ChildId, Editor.Id, Arg.Any<FilterParams>(), Arg.Any<CancellationToken>())
            .Returns(OperationResult<PaginatedData<TenantMemberDto>>.Ok(page));

        (await _sut.ListRoleMembersAsync(Editor.Id, new FilterParams())).Data.Should().BeSameAs(page);
    }

    // ── Remove ────────────────────────────────────────────────────

    [Theory]
    [InlineData(MembershipStatus.Active)]
    [InlineData(MembershipStatus.Pending)]
    public async Task RemoveMemberAsync_ActiveOrPendingMember_EndsTheMembershipAndAccess(MembershipStatus status)
    {
        GivenMembership(_membership with { Status = status });

        var result = await _sut.RemoveMemberAsync(MemberId);

        result.Success.Should().BeTrue(result.Message);
        await _memberships.Received(1).SetStatusAsync(_membership.Id, MembershipStatus.Inactive, Arg.Any<CancellationToken>());
        await _userRoles.Received(1).RemoveAssignmentsAsync(MemberId, null, TenantId, null, Arg.Any<CancellationToken>());
        await _store.Received(1).RevokeTenantAccessAsync(MemberId, TenantId, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task RemoveMemberAsync_MembershipsBelow_EndedTooInOneTransactionWithLocks()
    {
        var child = new MembershipDto(Guid.NewGuid(), MemberId, PermissionServiceKit.TenantLevelId, ChildId, _membership.Id, null, MembershipStatus.Active);
        _memberships.GetSubtreeAsync(MemberId, _membership.Id, Arg.Any<CancellationToken>())
            .Returns(OperationResult<List<MembershipDto>>.Ok([_membership, child]));

        (await _sut.RemoveMemberAsync(MemberId)).Success.Should().BeTrue();

        await _unitOfWork.Received(1).ExecuteInTransactionAsync(Arg.Any<Func<CancellationToken, Task>>(), Arg.Any<CancellationToken>());
        await _memberships.Received(1).LockAsync(
            Arg.Is<IReadOnlyList<Guid>>(ids => ids.SequenceEqual(new[] { _membership.Id, child.Id })), Arg.Any<CancellationToken>());
        await _memberships.Received(1).SetStatusAsync(child.Id, MembershipStatus.Inactive, Arg.Any<CancellationToken>());
        await _userRoles.Received(1).RemoveAssignmentsAsync(MemberId, null, ChildId, null, Arg.Any<CancellationToken>());
        await _store.Received(1).RevokeTenantAccessAsync(MemberId, ChildId, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task RemoveMemberAsync_AnyAncestor_StillAMemberAbove_MembershipBelowMovedNotEnded()
    {
        // Task 13: the child tenant membership hangs under the tenant one; the person is also a System member
        var system = SystemMembership();
        GivenMembership(system);
        var child = new MembershipDto(Guid.NewGuid(), MemberId, PermissionServiceKit.TenantLevelId, ChildId, _membership.Id, null, MembershipStatus.Active);
        GivenMembership(child);
        _memberships.GetSubtreeAsync(MemberId, _membership.Id, Arg.Any<CancellationToken>())
            .Returns(OperationResult<List<MembershipDto>>.Ok([_membership, child]));

        (await _sut.RemoveMemberAsync(MemberId)).Success.Should().BeTrue();

        // The new parent is locked first, then the subtree top down
        await _memberships.Received(1).LockAsync(
            Arg.Is<IReadOnlyList<Guid>>(ids => ids.SequenceEqual(new[] { system.Id, _membership.Id, child.Id })), Arg.Any<CancellationToken>());
        await _memberships.Received(1).SetParentAsync(child.Id, system.Id, Arg.Any<CancellationToken>());
        await _memberships.Received(1).SetStatusAsync(_membership.Id, MembershipStatus.Inactive, Arg.Any<CancellationToken>());
        await _memberships.DidNotReceive().SetStatusAsync(child.Id, Arg.Any<MembershipStatus>(), Arg.Any<CancellationToken>());
        await _userRoles.DidNotReceive().RemoveAssignmentsAsync(MemberId, null, ChildId, null, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task RemoveMemberAsync_AnyAncestor_NewParentEndedMeanwhile_ConflictAndNothingChanged()
    {
        var system = SystemMembership();
        GivenMembership(system);
        var child = new MembershipDto(Guid.NewGuid(), MemberId, PermissionServiceKit.TenantLevelId, ChildId, _membership.Id, null, MembershipStatus.Active);
        GivenMembership(child);
        _memberships.GetSubtreeAsync(MemberId, _membership.Id, Arg.Any<CancellationToken>())
            .Returns(OperationResult<List<MembershipDto>>.Ok([_membership, child]));
        // The System membership ends after the plan is made, before the rows are locked
        _memberships.LockAsync(Arg.Any<IReadOnlyList<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(_ => { GivenMembership(system with { Status = MembershipStatus.Inactive }); return new List<Guid>(); });

        var result = await _sut.RemoveMemberAsync(MemberId);

        result.StatusCode.Should().Be(409);
        await _memberships.DidNotReceiveWithAnyArgs().SetParentAsync(default, default, default);
        await _memberships.DidNotReceiveWithAnyArgs().SetStatusAsync(default, default, default);
    }

    [Fact]
    public async Task RemoveMemberAsync_ParentRule_StillAMemberAbove_MembershipBelowEnded()
    {
        GivenTenantRule(MembershipRule.Parent);
        GivenMembership(SystemMembership());
        var child = new MembershipDto(Guid.NewGuid(), MemberId, PermissionServiceKit.TenantLevelId, ChildId, _membership.Id, null, MembershipStatus.Active);
        _memberships.GetSubtreeAsync(MemberId, _membership.Id, Arg.Any<CancellationToken>())
            .Returns(OperationResult<List<MembershipDto>>.Ok([_membership, child]));

        (await _sut.RemoveMemberAsync(MemberId)).Success.Should().BeTrue();

        await _memberships.Received(1).SetStatusAsync(child.Id, MembershipStatus.Inactive, Arg.Any<CancellationToken>());
        await _memberships.DidNotReceiveWithAnyArgs().SetParentAsync(default, default, default);
    }

    [Fact]
    public async Task RemoveMemberAsync_NoneRule_MembershipBelowDetachedNotEnded()
    {
        GivenTenantRule(MembershipRule.None);
        var child = new MembershipDto(Guid.NewGuid(), MemberId, PermissionServiceKit.TenantLevelId, ChildId, _membership.Id, null, MembershipStatus.Active);
        _memberships.GetSubtreeAsync(MemberId, _membership.Id, Arg.Any<CancellationToken>())
            .Returns(OperationResult<List<MembershipDto>>.Ok([_membership, child]));

        (await _sut.RemoveMemberAsync(MemberId)).Success.Should().BeTrue();

        await _memberships.Received(1).SetParentAsync(child.Id, null, Arg.Any<CancellationToken>());
        await _memberships.DidNotReceive().SetStatusAsync(child.Id, Arg.Any<MembershipStatus>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task RemoveMemberAsync_AStepFails_RolledBackAndNoAccessEnded()
    {
        _userRoles.RemoveAssignmentsAsync(MemberId, null, TenantId, null, Arg.Any<CancellationToken>())
            .Returns(OperationResult<List<UserRoleDto>>.Fail("Try again.", 409));

        var result = await _sut.RemoveMemberAsync(MemberId);

        result.StatusCode.Should().Be(409);
        await _store.DidNotReceiveWithAnyArgs().RevokeTenantAccessAsync(default, default, default);
    }

    [Fact]
    public async Task RemoveMemberAsync_PendingMember_RevokesTheirInvitationBeforeEnding()
    {
        GivenMembership(_membership with { Status = MembershipStatus.Pending });

        (await _sut.RemoveMemberAsync(MemberId)).Success.Should().BeTrue();

        Received.InOrder(() =>
        {
            _invitations.RevokePendingForUserAsync(TenantId, MemberId, CallerId, Arg.Any<CancellationToken>());
            _memberships.SetStatusAsync(_membership.Id, MembershipStatus.Inactive, Arg.Any<CancellationToken>());
        });
    }

    [Fact]
    public async Task RemoveMemberAsync_ActiveMember_DoesNotTouchInvitations()
    {
        (await _sut.RemoveMemberAsync(MemberId)).Success.Should().BeTrue();

        await _invitations.DidNotReceiveWithAnyArgs().RevokePendingForUserAsync(default, default, default, default);
    }

    [Fact]
    public async Task RemoveMemberAsync_NotAMember_NotFound()
    {
        GivenMembership(_membership with { Status = MembershipStatus.Inactive });

        (await _sut.RemoveMemberAsync(MemberId)).StatusCode.Should().Be(404);
        await _memberships.DidNotReceiveWithAnyArgs().SetStatusAsync(default, default, default);
    }

    [Fact]
    public async Task RemoveMemberAsync_MemberIsTenantAdminAndCallerIsNot_Forbidden()
    {
        // auth.members.manage alone must not let someone remove a Tenant Admin
        GivenRoles(TenantId, Row(MemberId, TenantAdmin));

        var result = await _sut.RemoveMemberAsync(MemberId);

        result.StatusCode.Should().Be(403);
        result.Message.Should().Contain(AuthRoleNames.TenantAdmin);
        await _memberships.DidNotReceiveWithAnyArgs().SetStatusAsync(default, default, default);
    }

    [Fact]
    public async Task RemoveMemberAsync_LastTenantAdmin_Conflict()
    {
        // A System Admin removes the member, who is the tenant's only active Tenant Admin
        _permissions.IsSystemAdminAsync(CallerId, Arg.Any<CancellationToken>()).Returns(true);
        _userRoles.GetTenantAdminHoldersAsync(TenantId, Arg.Any<CancellationToken>())
            .Returns(OperationResult<List<UserRoleDto>>.Ok([Row(MemberId, TenantAdmin)]));
        GivenRoles(TenantId, Row(MemberId, TenantAdmin));

        var result = await _sut.RemoveMemberAsync(MemberId);

        result.ErrorCode.Should().Be(AuthErrorCodes.LastAdmin);
        await _memberships.DidNotReceiveWithAnyArgs().SetStatusAsync(default, default, default);
    }

    [Fact]
    public async Task RemoveMemberAsync_WithoutMembersManage_Forbidden()
    {
        GivenNoMembersManage();

        (await _sut.RemoveMemberAsync(MemberId)).StatusCode.Should().Be(403);
        await _memberships.DidNotReceiveWithAnyArgs().SetStatusAsync(default, default, default);
    }

    [Fact]
    public async Task RemoveMemberAsync_WithOnlyTheAddKey_Forbidden()
    {
        // GU-118: adding and removing are separate rights; holding auth.members.create does not remove anyone
        GivenNoMembersManage();
        GivenKey(PermissionKeysAuth.MembersCreate, null);

        (await _sut.RemoveMemberAsync(MemberId)).StatusCode.Should().Be(403);
        await _memberships.DidNotReceiveWithAnyArgs().SetStatusAsync(default, default, default);
    }

    [Fact]
    public async Task AddMemberAsync_WithOnlyTheRemoveKey_Forbidden()
    {
        GivenCurrentScope(PermissionServiceKit.Tenant(ChildId));
        GivenNoMembersManage();
        GivenKey(PermissionKeysAuth.MembersDelete, null);

        (await _sut.AddMemberAsync(MemberId)).StatusCode.Should().Be(403);
        await _memberships.DidNotReceiveWithAnyArgs().AddAsync(default!, default);
    }

    [Fact]
    public async Task RemoveMemberAsync_MembersManageOnlyAbove_NeedsManageBelowThere()
    {
        // At the child tenant; the right is held at the parent only
        GivenCurrentScope(PermissionServiceKit.Tenant(ChildId));
        var childMembership = _membership with { Id = Guid.NewGuid(), ScopeId = ChildId, ParentMembershipId = _membership.Id };
        GivenMembership(childMembership);
        GivenRoles(ChildId);
        GivenNoMembersManage();
        GivenMembersManage(TenantId);

        (await _sut.RemoveMemberAsync(MemberId)).StatusCode.Should().Be(403);

        _permissions.HasPermissionAtScopeAsync(
                CallerId, PermissionKeysAuth.ScopesDelegate, Arg.Is<ScopeRef>(s => s.ScopeId == TenantId), Arg.Any<CancellationToken>())
            .Returns(true);
        (await _sut.RemoveMemberAsync(MemberId)).Success.Should().BeTrue();
    }

    // ── Add ───────────────────────────────────────────────────────

    [Fact]
    public async Task AddMemberAsync_ActiveMemberOfTheParent_AddedUnderTheParentMembership()
    {
        GivenCurrentScope(PermissionServiceKit.Tenant(ChildId));

        var result = await _sut.AddMemberAsync(MemberId);

        result.StatusCode.Should().Be(201, result.Message);
        await _memberships.Received(1).AddAsync(
            Arg.Is<MembershipDto>(m => m.UserId == MemberId && m.ScopeId == ChildId && m.ParentMembershipId == _membership.Id
                && m.Status == MembershipStatus.Active),
            Arg.Any<CancellationToken>());
        await _memberships.Received(1).LockAsync(
            Arg.Is<IReadOnlyList<Guid>>(ids => ids.SequenceEqual(new[] { _membership.Id })), Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(MembershipStatus.Pending)]
    [InlineData(MembershipStatus.Inactive)]
    public async Task AddMemberAsync_NotAnActiveMemberOfTheParent_NotAMember(MembershipStatus parentStatus)
    {
        // G7: a Pending parent membership is not enough
        GivenCurrentScope(PermissionServiceKit.Tenant(ChildId));
        GivenMembership(_membership with { Status = parentStatus });

        var result = await _sut.AddMemberAsync(MemberId);

        result.StatusCode.Should().Be(409);
        result.ErrorCode.Should().Be(AuthErrorCodes.NotAMember);
        await _memberships.DidNotReceiveWithAnyArgs().AddAsync(default!, default);
    }

    [Fact]
    public async Task AddMemberAsync_TopLevelTenantOrSystem_BadRequest()
    {
        // D2: nobody is added to an organization without consent
        (await _sut.AddMemberAsync(MemberId)).StatusCode.Should().Be(400);

        GivenCurrentScope(PermissionServiceKit.SystemScope);
        (await _sut.AddMemberAsync(MemberId)).StatusCode.Should().Be(400);

        await _memberships.DidNotReceiveWithAnyArgs().AddAsync(default!, default);
    }

    [Fact]
    public async Task AddMemberAsync_InactiveMembershipThere_ReactivatedOnly()
    {
        GivenCurrentScope(PermissionServiceKit.Tenant(ChildId));
        var earlier = _membership with { Id = Guid.NewGuid(), ScopeId = ChildId, ParentMembershipId = _membership.Id, Status = MembershipStatus.Inactive };
        GivenMembership(earlier);

        var result = await _sut.AddMemberAsync(MemberId);

        result.StatusCode.Should().Be(200);
        result.Data!.Status.Should().Be(MembershipStatus.Active);
        await _memberships.Received(1).SetStatusAsync(earlier.Id, MembershipStatus.Active, Arg.Any<CancellationToken>());
        await _memberships.DidNotReceiveWithAnyArgs().AddAsync(default!, default);
    }

    [Fact]
    public async Task AddMemberAsync_WithoutMembersManage_Forbidden()
    {
        GivenCurrentScope(PermissionServiceKit.Tenant(ChildId));
        GivenNoMembersManage();

        (await _sut.AddMemberAsync(MemberId)).StatusCode.Should().Be(403);
    }

    [Fact]
    public async Task AddMemberAsync_AnyAncestor_MemberOnlyHigherUp_AddedUnderThatMembership()
    {
        // Task 13: not in the parent tenant, but a System member; the default rule accepts any scope above
        GivenCurrentScope(PermissionServiceKit.Tenant(ChildId));
        GivenMembership(_membership with { Status = MembershipStatus.Inactive });
        var system = SystemMembership();
        GivenMembership(system);

        var result = await _sut.AddMemberAsync(MemberId);

        result.StatusCode.Should().Be(201, result.Message);
        await _memberships.Received(1).AddAsync(
            Arg.Is<MembershipDto>(m => m.ScopeId == ChildId && m.ParentMembershipId == system.Id), Arg.Any<CancellationToken>());
        await _memberships.Received(1).LockAsync(
            Arg.Is<IReadOnlyList<Guid>>(ids => ids.SequenceEqual(new[] { system.Id })), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AddMemberAsync_AnyAncestor_NoMembershipAbove_NotAMemberNamingTheScopesAbove()
    {
        GivenCurrentScope(PermissionServiceKit.Tenant(ChildId));
        GivenMembership(_membership with { Status = MembershipStatus.Pending });

        var result = await _sut.AddMemberAsync(MemberId);

        result.ErrorCode.Should().Be(AuthErrorCodes.NotAMember);
        result.Message.Should().Contain($"Tenant {TenantId} or System");
        await _memberships.DidNotReceiveWithAnyArgs().AddAsync(default!, default);
    }

    [Fact]
    public async Task AddMemberAsync_ParentRule_MemberOnlyHigherUp_NotAMember()
    {
        GivenTenantRule(MembershipRule.Parent);
        GivenCurrentScope(PermissionServiceKit.Tenant(ChildId));
        GivenMembership(_membership with { Status = MembershipStatus.Inactive });
        GivenMembership(SystemMembership());

        var result = await _sut.AddMemberAsync(MemberId);

        result.ErrorCode.Should().Be(AuthErrorCodes.NotAMember);
        result.Message.Should().NotContain("System");
        await _memberships.DidNotReceiveWithAnyArgs().AddAsync(default!, default);
    }

    [Fact]
    public async Task AddMemberAsync_NoneRule_InvitationRequired()
    {
        GivenTenantRule(MembershipRule.None);
        GivenCurrentScope(PermissionServiceKit.Tenant(ChildId));

        var result = await _sut.AddMemberAsync(MemberId);

        result.StatusCode.Should().Be(400);
        result.ErrorCode.Should().Be(AuthErrorCodes.InvitationRequired);
        await _memberships.DidNotReceiveWithAnyArgs().AddAsync(default!, default);
    }

    [Fact]
    public async Task AddMemberAsync_InactiveMembershipUnderAnEndedParent_ReactivatedUnderTheParentFoundNow()
    {
        GivenCurrentScope(PermissionServiceKit.Tenant(ChildId));
        GivenMembership(_membership with { Status = MembershipStatus.Inactive });
        var system = SystemMembership();
        GivenMembership(system);
        var earlier = _membership with { Id = Guid.NewGuid(), ScopeId = ChildId, ParentMembershipId = _membership.Id, Status = MembershipStatus.Inactive };
        GivenMembership(earlier);

        var result = await _sut.AddMemberAsync(MemberId);

        result.StatusCode.Should().Be(200, result.Message);
        result.Data!.ParentMembershipId.Should().Be(system.Id);
        await _memberships.Received(1).SetParentAsync(earlier.Id, system.Id, Arg.Any<CancellationToken>());
        await _memberships.Received(1).SetStatusAsync(earlier.Id, MembershipStatus.Active, Arg.Any<CancellationToken>());
    }

    // ── Bulk add and candidates (task 13) ──────────────────────────

    [Fact]
    public async Task AddMembersAsync_NoPeopleOrMoreThan100_BadRequest()
    {
        GivenCurrentScope(PermissionServiceKit.Tenant(ChildId));

        (await _sut.AddMembersAsync(new AddMembersDto([]))).StatusCode.Should().Be(400);
        (await _sut.AddMembersAsync(new AddMembersDto(Enumerable.Range(0, 101).Select(_ => Guid.NewGuid()).ToList()))).StatusCode.Should().Be(400);
        await _memberships.DidNotReceiveWithAnyArgs().AddAsync(default!, default);
    }

    [Fact]
    public async Task AddMembersAsync_SomeDoNotMeetTheRule_OthersAddedAndEachReported()
    {
        GivenCurrentScope(PermissionServiceKit.Tenant(ChildId));
        var outsider = Guid.NewGuid();

        var result = await _sut.AddMembersAsync(new AddMembersDto([MemberId, outsider, MemberId]));

        result.StatusCode.Should().Be(200, result.Message);
        result.Data.Should().HaveCount(2);
        result.Data![0].Should().Be(new AddMemberOutcomeDto(MemberId, true, null, null, null));
        result.Data[1].UserId.Should().Be(outsider);
        result.Data[1].Added.Should().BeFalse();
        result.Data[1].ErrorCode.Should().Be(AuthErrorCodes.NotAMember);
        await _memberships.Received(1).AddAsync(Arg.Is<MembershipDto>(m => m.UserId == MemberId), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AddMembersAsync_RoleTheCallerCannotGive_ForbiddenAndNobodyAdded()
    {
        GivenCurrentScope(PermissionServiceKit.Tenant(ChildId));
        _userRoleService.CanGrantRoleAsync(Editor.Id, Arg.Any<CancellationToken>()).Returns(OperationResult<bool>.Ok(false));

        var result = await _sut.AddMembersAsync(new AddMembersDto([MemberId], Editor.Id));

        result.StatusCode.Should().Be(403);
        await _memberships.DidNotReceiveWithAnyArgs().AddAsync(default!, default);
    }

    [Fact]
    public async Task AddMembersAsync_WithRole_GivesItToEachAdded_AndReportsARoleThatFailed()
    {
        GivenCurrentScope(PermissionServiceKit.Tenant(ChildId));
        var second = Guid.NewGuid();
        var secondsTenantMembership = _membership with { Id = Guid.NewGuid(), UserId = second };
        _known.Add(secondsTenantMembership);
        _memberships.GetAsync(second, Arg.Is<ScopeRef>(s => s.ScopeId == TenantId), Arg.Any<CancellationToken>())
            .Returns(OperationResult<MembershipDto>.Ok(secondsTenantMembership));
        _memberships.GetForUserAsync(second, Arg.Any<Guid?>(), Arg.Any<CancellationToken>())
            .Returns(_ => OperationResult<List<MembershipDto>>.Ok(_known.Where(m => m.UserId == second).ToList()));
        _userRoleService.CanGrantRoleAsync(Editor.Id, Arg.Any<CancellationToken>()).Returns(OperationResult<bool>.Ok(true));
        _userRoleService.AssignRoleAsync(MemberId, Editor.Id, Arg.Any<CancellationToken>())
            .Returns(OperationResult<UserRoleDto>.Ok(Row(MemberId, Editor)));
        _userRoleService.AssignRoleAsync(second, Editor.Id, Arg.Any<CancellationToken>())
            .Returns(OperationResult<UserRoleDto>.Fail("Denied.", 403, AuthErrorCodes.PermissionNotHeld));

        var result = await _sut.AddMembersAsync(new AddMembersDto([MemberId, second], Editor.Id));

        result.Data.Should().Equal(
            new AddMemberOutcomeDto(MemberId, true, true, null, null),
            new AddMemberOutcomeDto(second, true, false, AuthErrorCodes.PermissionNotHeld, "Denied."));
    }

    [Fact]
    public async Task AddMembersAsync_AtTheTopLevel_BadRequestBeforeAnyone()
    {
        var result = await _sut.AddMembersAsync(new AddMembersDto([MemberId]));

        result.StatusCode.Should().Be(400);
        await _memberships.DidNotReceiveWithAnyArgs().AddAsync(default!, default);
    }

    [Theory]
    [InlineData(MembershipRule.AnyAncestor, 2)]
    [InlineData(MembershipRule.Parent, 1)]
    public async Task ListAddableMembersAsync_AsksForTheScopesTheRuleAccepts(MembershipRule rule, int scopes)
    {
        GivenTenantRule(rule);
        GivenCurrentScope(PermissionServiceKit.Tenant(ChildId));
        _memberships.ListCandidatesAsync(default!, default, default!, default).ReturnsForAnyArgs(
            OperationResult<PaginatedData<MemberCandidateDto>>.Ok(new PaginatedData<MemberCandidateDto>
            {
                Items = [new MemberCandidateDto(MemberId, "m@test", "M", [ScopeIds.System, TenantId])],
                PageNumber = 1,
                PageSize = 10,
                TotalRecords = 1
            }));

        var result = await _sut.ListAddableMembersAsync(new FilterParams());

        await _memberships.Received(1).ListCandidatesAsync(
            Arg.Is<IReadOnlyCollection<ScopeRef>>(s => s.Count == scopes && s.First().ScopeId == TenantId),
            PermissionServiceKit.Tenant(ChildId), Arg.Any<FilterParams>(), Arg.Any<CancellationToken>());
        // The nearest scope above where they are a member
        result.Data!.Items.Should().ContainSingle().Which.MemberOfScopeId.Should().Be(TenantId);
    }

    [Fact]
    public async Task ListAddableMembersAsync_WithoutMembersManage_Forbidden()
    {
        GivenCurrentScope(PermissionServiceKit.Tenant(ChildId));
        GivenNoMembersManage();

        (await _sut.ListAddableMembersAsync(new FilterParams())).StatusCode.Should().Be(403);
    }

    [Fact]
    public async Task AddSystemMemberAsync_UnknownEmail_NotFound()
    {
        _users.GetByEmailAsync("nobody@example.com", null, Arg.Any<CancellationToken>()).Returns(OperationResult<UserDto>.NotFound());

        (await _sut.AddSystemMemberAsync(" nobody@example.com ")).StatusCode.Should().Be(404);
    }

    [Fact]
    public async Task AddSystemMemberAsync_KnownUser_SystemMembershipWithoutParent()
    {
        _users.GetByEmailAsync("ops@example.com", null, Arg.Any<CancellationToken>())
            .Returns(OperationResult<UserDto>.Ok(new UserDto(MemberId, "kc-ops", "ops@example.com", "Ops", true)));

        var result = await _sut.AddSystemMemberAsync("ops@example.com");

        result.StatusCode.Should().Be(201, result.Message);
        await _memberships.Received(1).AddAsync(
            Arg.Is<MembershipDto>(m => m.UserId == MemberId && m.ScopeId == ScopeIds.System && m.ParentMembershipId == null),
            Arg.Any<CancellationToken>());
    }

    // ── Attributes ────────────────────────────────────────────────

    [Theory]
    [InlineData(nameof(IMemberManagementService.AddMemberAsync))]
    [InlineData(nameof(IMemberManagementService.RemoveMemberAsync))]
    public void Interface_AddAndRemove_CheckedByTheService(string method)
        => typeof(IMemberManagementService).GetMethod(method)!.GetCustomAttribute<RequiresPermissionAttribute>().Should().BeNull();

    [Theory]
    [InlineData(nameof(IMemberManagementService.AddSystemMemberAsync))]
    [InlineData(nameof(IMemberManagementService.ListSystemMembersAsync))]
    [InlineData(nameof(IMemberManagementService.RemoveSystemMemberAsync))]
    public void Interface_SystemMembers_SystemAdminOnly(string method)
        => typeof(IMemberManagementService).GetMethod(method)!
            .GetCustomAttribute<RequiresSystemAdminAttribute>().Should().NotBeNull();

    // ── System members (GU-105 task 10) ───────────────────────────

    [Fact]
    public async Task RemoveSystemMemberAsync_LastSystemAdmin_ConflictAndNothingEnded()
    {
        var systemAdminRole = Guid.NewGuid();
        var systemMembership = _membership with { Id = Guid.NewGuid(), LevelId = PermissionServiceKit.SystemLevelId, ScopeId = ScopeIds.System };
        GivenMembership(systemMembership);
        GivenRoles(ScopeIds.System);
        _userRoles.GetScopedGrantsAsync(MemberId, Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(OperationResult<List<ScopedGrantDto>>.Ok([
                new ScopedGrantDto(PermissionServiceKit.SystemLevelId, ScopeIds.System, systemAdminRole, AuthRoleNames.SystemAdmin, true,
                    PermissionServiceKit.SystemLevelId, null, null, null, null)
            ]));
        _userRoles.GetActiveHolderIdsAsync(systemAdminRole, Arg.Any<CancellationToken>()).Returns(OperationResult<List<Guid>>.Ok([MemberId]));

        var result = await _sut.RemoveSystemMemberAsync(MemberId);

        result.ErrorCode.Should().Be(AuthErrorCodes.LastSuperAdmin);
        await _memberships.DidNotReceiveWithAnyArgs().SetStatusAsync(default, default, default);
    }

    [Fact]
    public async Task ListSystemMembersAsync_ReadsTheSystemScope()
    {
        var page = new PaginatedData<TenantMemberDto> { Items = [], PageNumber = 1, PageSize = 10, TotalRecords = 0 };
        _userTenants.GetMembersAsync(ScopeIds.System, Arg.Any<FilterParams>(), Arg.Any<CancellationToken>())
            .Returns(OperationResult<PaginatedData<TenantMemberDto>>.Ok(page));

        (await _sut.ListSystemMembersAsync(new FilterParams())).Data.Should().BeSameAs(page);
    }

    // ── Helpers ───────────────────────────────────────────────────

    private void GivenCurrentScope(ScopeRef? scope)
        => _currentScope.GetAsync(Arg.Any<CancellationToken>()).Returns(scope);

    /// <summary>The Tenant level's membership rule (the default is AnyAncestor).</summary>
    private void GivenTenantRule(MembershipRule rule)
        => _registry.GetAsync(PermissionServiceKit.TenantLevelId, Arg.Any<CancellationToken>())
            .Returns(new ScopeLevelDto(
                PermissionServiceKit.TenantLevelId, ScopeLevelKeys.Tenant, "Tenant", null, PermissionServiceKit.SystemLevelId, true, true, 1, rule));

    /// <summary>An Active System membership of the member.</summary>
    private static MembershipDto SystemMembership()
        => new(Guid.NewGuid(), MemberId, PermissionServiceKit.SystemLevelId, ScopeIds.System, null, null, MembershipStatus.Active);

    /// <summary>The member's membership (its scope and subtree of one); also listed among their memberships.</summary>
    private void GivenMembership(MembershipDto membership)
    {
        _known.RemoveAll(m => m.Id == membership.Id);
        _known.Add(membership);
        _memberships.GetAsync(MemberId, Arg.Is<ScopeRef>(s => s.ScopeId == membership.ScopeId), Arg.Any<CancellationToken>())
            .Returns(OperationResult<MembershipDto>.Ok(membership));
        _memberships.GetSubtreeAsync(MemberId, membership.Id, Arg.Any<CancellationToken>())
            .Returns(OperationResult<List<MembershipDto>>.Ok([membership]));
    }

    private void GivenRoles(Guid scopeId, params UserRoleDto[] rows)
        => _userRoles.GetAllForTenantAsync(MemberId, scopeId, Arg.Any<CancellationToken>())
            .Returns(OperationResult<List<UserRoleDto>>.Ok(rows.ToList()));

    /// <summary>The caller holds the keys to add and to remove members at the scope (anywhere when null).</summary>
    private void GivenMembersManage(Guid? scopeId)
    {
        GivenKey(PermissionKeysAuth.MembersCreate, scopeId);
        GivenKey(PermissionKeysAuth.MembersDelete, scopeId);
    }

    /// <summary>The caller holds one key at the scope (anywhere when null).</summary>
    private void GivenKey(string key, Guid? scopeId)
        => _permissions.HasPermissionAtScopeAsync(
                CallerId, key,
                scopeId is { } id ? Arg.Is<ScopeRef>(s => s.ScopeId == id) : Arg.Any<ScopeRef>(),
                Arg.Any<CancellationToken>())
            .Returns(true);

    private void GivenNoMembersManage()
    {
        _permissions.HasPermissionAtScopeAsync(CallerId, PermissionKeysAuth.MembersCreate, Arg.Any<ScopeRef>(), Arg.Any<CancellationToken>())
            .Returns(false);
        _permissions.HasPermissionAtScopeAsync(CallerId, PermissionKeysAuth.MembersDelete, Arg.Any<ScopeRef>(), Arg.Any<CancellationToken>())
            .Returns(false);
    }

    private static UserRoleDto Row(Guid userId, RoleDto role) => new(Guid.NewGuid(), userId, role.Id, role.TenantId, role.Name);
}
