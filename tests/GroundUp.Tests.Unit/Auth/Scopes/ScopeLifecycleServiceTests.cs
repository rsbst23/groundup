using FluentAssertions;
using GroundUp.Auth.Core.Abstractions;
using GroundUp.Auth.Core.Dtos;
using GroundUp.Auth.Core.Enums;
using GroundUp.Auth.Data.Abstractions;
using GroundUp.Auth.Services;
using GroundUp.Auth.Services.Membership;
using GroundUp.Auth.Services.Roles;
using GroundUp.Auth.Services.Scopes;
using GroundUp.Core.Abstractions;
using GroundUp.Core.Results;
using GroundUp.Core.Scopes;
using GroundUp.Data.Abstractions;
using GroundUp.Tests.Unit.Auth.TestHelpers;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace GroundUp.Tests.Unit.Auth.Scopes;

/// <summary>
/// GU-105 design §7: the creator of a scope becomes its Admin (under their membership of the parent),
/// a System Admin outside the parent gets nothing, anyone else is refused; a deleted scope's access
/// data goes in one transaction, then caches and sessions. A child tenant stands in for a level below.
/// </summary>
public sealed class ScopeLifecycleServiceTests
{
    private static readonly Guid ParentId = Guid.NewGuid();
    private static readonly Guid ChildId = Guid.NewGuid();
    private static readonly Guid CreatorId = Guid.NewGuid();
    private static readonly RoleDto LevelAdmin = new(Guid.NewGuid(), "Tenant Admin", null, RoleType.Application, ScopeIds.System, true);

    private readonly IScopeChainService _chains = ScopeStubs.Chains(new Dictionary<Guid, Guid> { [ChildId] = ParentId });
    private readonly IMembershipRepository _memberships = Substitute.For<IMembershipRepository>();
    private readonly IRoleRepository _roles = Substitute.For<IRoleRepository>();
    private readonly IUserRepository _users = Substitute.For<IUserRepository>();
    private readonly IPermissionService _permissions = Substitute.For<IPermissionService>();
    private readonly IRoleGrantWriter _grants = Substitute.For<IRoleGrantWriter>();
    private readonly IScopeCleanupRepository _cleanup = Substitute.For<IScopeCleanupRepository>();
    private readonly IUnitOfWork _unitOfWork = Substitute.For<IUnitOfWork>();
    private readonly ITokenRevocationStore _store = Substitute.For<ITokenRevocationStore>();
    private readonly PermissionCacheVersions _versions = new();
    private readonly MembershipDto _parentMembership = new(Guid.NewGuid(), CreatorId, PermissionServiceKit.TenantLevelId, ParentId, null, "ext", MembershipStatus.Active);
    private readonly ScopeLifecycleService _sut;

    public ScopeLifecycleServiceTests()
    {
        _memberships.GetAsync(Arg.Any<Guid>(), Arg.Any<ScopeRef>(), Arg.Any<CancellationToken>()).Returns(OperationResult<MembershipDto>.NotFound());
        GivenMembership(_parentMembership);
        _memberships.AddAsync(Arg.Any<MembershipDto>(), Arg.Any<CancellationToken>())
            .Returns(call => OperationResult<MembershipDto>.Ok(call.Arg<MembershipDto>() with { Id = Guid.NewGuid() }, statusCode: 201));
        _memberships.SetStatusAsync(Arg.Any<Guid>(), Arg.Any<MembershipStatus>(), Arg.Any<CancellationToken>()).Returns(OperationResult.Ok());
        _users.GetByIdAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(OperationResult<UserDto>.NotFound());
        _roles.GetLevelAdminAsync(PermissionServiceKit.TenantLevelId, Arg.Any<CancellationToken>()).Returns(OperationResult<RoleDto>.Ok(LevelAdmin));
        _grants.GrantAtAsync(default, default!, default, default, default, default)
            .ReturnsForAnyArgs(call => OperationResult<RoleGrantResult>.Ok(new RoleGrantResult(
                new UserRoleDto(Guid.NewGuid(), call.ArgAt<Guid>(0), LevelAdmin.Id, call.ArgAt<ScopeRef>(2).ScopeId, LevelAdmin.Name, RoleAssignmentSource.Provisioning),
                Created: true)));
        _unitOfWork.ExecuteInTransactionAsync(Arg.Any<Func<CancellationToken, Task>>(), Arg.Any<CancellationToken>())
            .Returns(async call => { await call.Arg<Func<CancellationToken, Task>>()(CancellationToken.None); return OperationResult.Ok(); });

        var revoker = new ScopeAccessRevoker(_store, new MemoryCache(new MemoryCacheOptions()), NullLogger<ScopeAccessRevoker>.Instance, versions: _versions);
        _sut = new ScopeLifecycleService(
            _chains, _memberships, _roles, _users, _permissions, _grants, _cleanup, _unitOfWork, revoker, _versions,
            NullLogger<ScopeLifecycleService>.Instance);
    }

    private static ScopeRef Parent => PermissionServiceKit.Tenant(ParentId);

    private static ScopeRef Child => PermissionServiceKit.Tenant(ChildId);

    // ── CanCreateUnderAsync ───────────────────────────────────────

    [Fact]
    public async Task CanCreateUnder_ActiveMemberOfTheParent_Allowed()
        => (await _sut.CanCreateUnderAsync(Parent, CreatorId)).Success.Should().BeTrue();

    [Fact]
    public async Task CanCreateUnder_NotAMember_Forbidden()
        => (await _sut.CanCreateUnderAsync(Parent, Guid.NewGuid())).StatusCode.Should().Be(403);

    [Fact]
    public async Task CanCreateUnder_PendingMember_Forbidden()
    {
        GivenMembership(_parentMembership with { Status = MembershipStatus.Pending });

        (await _sut.CanCreateUnderAsync(Parent, CreatorId)).StatusCode.Should().Be(403);
    }

    [Fact]
    public async Task CanCreateUnder_SystemAdminOutsideTheParent_Allowed()
    {
        var admin = Guid.NewGuid();
        _permissions.IsSystemAdminAsync(admin, Arg.Any<CancellationToken>()).Returns(true);

        (await _sut.CanCreateUnderAsync(Parent, admin)).Success.Should().BeTrue();
    }

    [Fact]
    public async Task CanCreateUnder_System_AnyoneSignedIn_NoUser401()
    {
        (await _sut.CanCreateUnderAsync(PermissionServiceKit.SystemScope, Guid.NewGuid())).Success.Should().BeTrue();
        (await _sut.CanCreateUnderAsync(PermissionServiceKit.SystemScope, Guid.Empty)).StatusCode.Should().Be(401);
    }

    // ── OnScopeCreatedAsync ───────────────────────────────────────

    [Fact]
    public async Task OnScopeCreated_Creator_MemberUnderTheirParentMembershipAndLevelAdmin_PublishedAfterCommit()
    {
        var result = await _sut.OnScopeCreatedAsync(Child, CreatorId);

        result.Success.Should().BeTrue(result.Message);
        await _memberships.Received(1).AddAsync(
            Arg.Is<MembershipDto>(m => m.UserId == CreatorId && m.ScopeId == ChildId && m.ParentMembershipId == _parentMembership.Id
                && m.Status == MembershipStatus.Active),
            Arg.Any<CancellationToken>());
        await _grants.Received(1).GrantAtAsync(
            CreatorId, LevelAdmin, Child, RoleAssignmentSource.Provisioning, true, Arg.Any<CancellationToken>());
        Received.InOrder(() =>
        {
            _unitOfWork.ExecuteInTransactionAsync(Arg.Any<Func<CancellationToken, Task>>(), Arg.Any<CancellationToken>());
            _grants.PublishGrantedAsync(Arg.Any<RoleGrantResult>(), Arg.Any<CancellationToken>());
        });
    }

    [Fact]
    public async Task OnScopeCreated_InactiveMembershipThere_Reactivated()
    {
        var earlier = new MembershipDto(Guid.NewGuid(), CreatorId, PermissionServiceKit.TenantLevelId, ChildId, _parentMembership.Id, null, MembershipStatus.Inactive);
        GivenMembership(earlier);

        (await _sut.OnScopeCreatedAsync(Child, CreatorId)).Success.Should().BeTrue();

        await _memberships.Received(1).SetStatusAsync(earlier.Id, MembershipStatus.Active, Arg.Any<CancellationToken>());
        await _memberships.DidNotReceiveWithAnyArgs().AddAsync(default!, default);
    }

    [Fact]
    public async Task OnScopeCreated_SystemAdminOutsideTheParent_NoMembershipOrRole()
    {
        // Agreed with Rob: they can already enter and manage it
        var admin = Guid.NewGuid();
        _permissions.IsSystemAdminAsync(admin, Arg.Any<CancellationToken>()).Returns(true);

        (await _sut.OnScopeCreatedAsync(Child, admin)).Success.Should().BeTrue();

        await _memberships.DidNotReceiveWithAnyArgs().AddAsync(default!, default);
        await _grants.DidNotReceiveWithAnyArgs().GrantAtAsync(default, default!, default, default, default, default);
    }

    [Fact]
    public async Task OnScopeCreated_NotAMemberOfTheParent_ForbiddenAndNothingAdded()
    {
        var result = await _sut.OnScopeCreatedAsync(Child, Guid.NewGuid());

        result.StatusCode.Should().Be(403);
        await _memberships.DidNotReceiveWithAnyArgs().AddAsync(default!, default);
        await _grants.DidNotReceiveWithAnyArgs().PublishGrantedAsync(default!, default);
    }

    [Fact]
    public async Task OnScopeCreated_LevelHasNoAdminRole_FailsAndPublishesNothing()
    {
        _roles.GetLevelAdminAsync(PermissionServiceKit.TenantLevelId, Arg.Any<CancellationToken>()).Returns(OperationResult<RoleDto>.NotFound());

        var result = await _sut.OnScopeCreatedAsync(Child, CreatorId);

        result.StatusCode.Should().Be(500);
        await _grants.DidNotReceiveWithAnyArgs().PublishGrantedAsync(default!, default);
    }

    [Fact]
    public async Task OnScopeCreated_UnknownScope_NotFound()
    {
        var chains = Substitute.For<IScopeChainService>();
        var sut = new ScopeLifecycleService(
            chains, _memberships, _roles, _users, _permissions, _grants, _cleanup, _unitOfWork,
            new ScopeAccessRevoker(_store, new MemoryCache(new MemoryCacheOptions()), NullLogger<ScopeAccessRevoker>.Instance), _versions,
            NullLogger<ScopeLifecycleService>.Instance);

        (await sut.OnScopeCreatedAsync(Child, CreatorId)).StatusCode.Should().Be(404);
    }

    // ── OnScopeDeletedAsync ───────────────────────────────────────

    [Fact]
    public async Task OnScopeDeleted_Cleaned_EvictsTheChainBumpsAndEndsEachMembersAccess()
    {
        var member = Guid.NewGuid();
        _cleanup.DeleteScopeAccessAsync(ChildId, Arg.Any<CancellationToken>())
            .Returns(OperationResult<ScopeCleanupDto>.Ok(new ScopeCleanupDto(
                [new UserRoleDto(Guid.NewGuid(), member, LevelAdmin.Id, ChildId, LevelAdmin.Name)], [], [])));

        var result = await _sut.OnScopeDeletedAsync(Child);

        result.Success.Should().BeTrue(result.Message);
        _chains.Received(1).Evict(Child);
        _versions.Current(ChildId).Should().Be(1);
        await _store.Received(1).RevokeTenantAccessAsync(member, ChildId, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task OnScopeDeleted_RolesUsedElsewhere_ConflictAndNothingEvicted()
    {
        _cleanup.DeleteScopeAccessAsync(ChildId, Arg.Any<CancellationToken>())
            .Returns(OperationResult<ScopeCleanupDto>.Fail("in use", 409, GroundUp.Core.ErrorCodes.Conflict, ["A role of this scope is assigned in another scope."]));

        var result = await _sut.OnScopeDeletedAsync(Child);

        result.StatusCode.Should().Be(409);
        result.Errors.Should().ContainSingle();
        _chains.DidNotReceive().Evict(Arg.Any<ScopeRef>());
        await _store.DidNotReceiveWithAnyArgs().RevokeTenantAccessAsync(default, default, default);
    }

    private void GivenMembership(MembershipDto membership)
        => _memberships.GetAsync(membership.UserId, Arg.Is<ScopeRef>(s => s.ScopeId == membership.ScopeId), Arg.Any<CancellationToken>())
            .Returns(OperationResult<MembershipDto>.Ok(membership));
}
