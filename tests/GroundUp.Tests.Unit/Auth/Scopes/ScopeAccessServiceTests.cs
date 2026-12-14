using FluentAssertions;
using GroundUp.Auth.Core;
using GroundUp.Auth.Core.Dtos;
using GroundUp.Auth.Core.Enums;
using GroundUp.Auth.Data.Abstractions;
using GroundUp.Auth.Services;
using GroundUp.Auth.Services.Events;
using GroundUp.Auth.Services.Roles;
using GroundUp.Auth.Services.Scopes;
using GroundUp.Core.Abstractions;
using GroundUp.Core.Results;
using GroundUp.Core.Scopes;
using GroundUp.Events;
using GroundUp.Tests.Unit.Auth.TestHelpers;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace GroundUp.Tests.Unit.Auth.Scopes;

/// <summary>
/// GU-116 task 1: <see cref="ScopeAccessService"/>'s order of checks, the cache bump and the events.
/// Scopes are tenants (<see cref="ScopeStubs"/>); a child tenant has a parent below System.
/// </summary>
public sealed class ScopeAccessServiceTests
{
    private static readonly Guid ParentId = Guid.NewGuid();
    private static readonly Guid ChildId = Guid.NewGuid();
    private static readonly Guid CallerId = Guid.NewGuid();
    private static readonly RoleDto Viewer = new(Guid.NewGuid(), "Viewer", null, RoleType.Custom, ParentId, false);
    private static readonly RoleDto Editor = new(Guid.NewGuid(), "Editor", null, RoleType.Custom, ParentId, false);
    private static readonly RoleDto TenantAdminRole = new(Guid.NewGuid(), AuthRoleNames.TenantAdmin, null, RoleType.Application, ScopeIds.System, true);

    private readonly ICurrentUser _currentUser = Substitute.For<ICurrentUser>();
    private readonly IRoleRepository _roles = RoleRepositoryStubs.WithoutGrants().WithScopedRoles(Viewer, Editor, TenantAdminRole);
    private readonly IScopeImplicitRoleRepository _implicitRoles = Substitute.For<IScopeImplicitRoleRepository>();
    private readonly IMembershipRepository _memberships = Substitute.For<IMembershipRepository>();
    private readonly IPermissionService _permissions = Substitute.For<IPermissionService>();
    private readonly IUserRoleRepository _userRoles = Substitute.For<IUserRoleRepository>();
    private readonly IEventBus _eventBus = Substitute.For<IEventBus>();
    private readonly PermissionCacheVersions _versions = new();
    private readonly ScopeAccessService _sut;

    public ScopeAccessServiceTests()
    {
        _currentUser.UserId.Returns(CallerId);
        _implicitRoles.SetAsync(Arg.Any<ScopeImplicitRoleDto>(), Arg.Any<CancellationToken>())
            .Returns(call => OperationResult<ScopeImplicitRoleDto>.Ok(call.ArgAt<ScopeImplicitRoleDto>(0)));
        var chains = ScopeStubs.Chains(new Dictionary<Guid, Guid> { [ChildId] = ParentId });
        var registry = ScopeStubs.Registry();
        var policy = new RoleGrantPolicy(_userRoles, _roles, _permissions, chains, registry, []);
        _sut = new ScopeAccessService(
            _currentUser, registry, chains, _roles, _implicitRoles, _memberships, _permissions, policy, _versions,
            NullLogger<ScopeAccessService>.Instance, _eventBus);
    }

    [Fact]
    public async Task Set_NotSignedIn_Unauthorized()
    {
        _currentUser.UserId.Returns(Guid.Empty);

        var result = await _sut.SetImplicitRoleAsync(ScopeLevelKeys.Tenant, ChildId, Viewer.Id);

        result.StatusCode.Should().Be(401);
    }

    [Fact]
    public async Task Set_UnknownLevel_NotFound()
    {
        GivenSystemAdmin();

        var result = await _sut.SetImplicitRoleAsync("nope", ChildId, Viewer.Id);

        result.StatusCode.Should().Be(404);
        result.ErrorCode.Should().Be(AuthErrorCodes.ScopeNotFound);
    }

    [Fact]
    public async Task Set_ScopeTheCallerCannotEnter_NotFoundAndNothingRead()
    {
        ScopeStubs.GivenHolds(_permissions, CallerId);

        var result = await _sut.SetImplicitRoleAsync(ScopeLevelKeys.Tenant, ChildId, Viewer.Id);

        result.StatusCode.Should().Be(404);
        await _implicitRoles.DidNotReceiveWithAnyArgs().GetAsync(default);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Set_SystemOrATopLevelTenant_ScopeHasNoParent(bool atSystem)
    {
        GivenSystemAdmin();

        var result = atSystem
            ? await _sut.SetImplicitRoleAsync(ScopeLevelKeys.System, ScopeIds.System, Viewer.Id)
            : await _sut.SetImplicitRoleAsync(ScopeLevelKeys.Tenant, ParentId, Viewer.Id);

        result.StatusCode.Should().Be(400);
        result.ErrorCode.Should().Be(AuthErrorCodes.ScopeHasNoParent);
    }

    [Fact]
    public async Task Set_ABuiltInRole_Refused()
    {
        GivenSystemAdmin();

        var result = await _sut.SetImplicitRoleAsync(ScopeLevelKeys.Tenant, ChildId, TenantAdminRole.Id);

        result.StatusCode.Should().Be(400);
        result.ErrorCode.Should().Be(AuthErrorCodes.RoleIsBuiltIn);
    }

    [Fact]
    public async Task Set_AnUnknownRole_NotFound()
    {
        GivenSystemAdmin();

        var result = await _sut.SetImplicitRoleAsync(ScopeLevelKeys.Tenant, ChildId, Guid.NewGuid());

        result.StatusCode.Should().Be(404);
    }

    [Fact]
    public async Task Set_AMemberWithoutTheRight_ForbiddenAndNothingSaved()
    {
        _memberships.GetAsync(CallerId, PermissionServiceKit.Tenant(ChildId), Arg.Any<CancellationToken>())
            .Returns(OperationResult<MembershipDto>.Ok(
                new MembershipDto(Guid.NewGuid(), CallerId, PermissionServiceKit.TenantLevelId, ChildId, null, null, MembershipStatus.Active)));

        var result = await _sut.SetImplicitRoleAsync(ScopeLevelKeys.Tenant, ChildId, Viewer.Id);

        result.StatusCode.Should().Be(403);
        await _implicitRoles.DidNotReceiveWithAnyArgs().SetAsync(default!);
        _versions.Current(ChildId).Should().Be(0);
    }

    [Fact]
    public async Task Set_New_SavesWithTheParentBumpsTheScopeAndPublishes()
    {
        GivenSystemAdmin();

        var result = await _sut.SetImplicitRoleAsync(ScopeLevelKeys.Tenant, ChildId, Viewer.Id);

        result.Success.Should().BeTrue(result.Message);
        result.Data!.RoleId.Should().Be(Viewer.Id);
        result.Data.ParentScopeId.Should().Be(ParentId);
        await _implicitRoles.Received(1).SetAsync(
            new ScopeImplicitRoleDto(PermissionServiceKit.TenantLevelId, ChildId, PermissionServiceKit.TenantLevelId, ParentId, Viewer.Id),
            Arg.Any<CancellationToken>());
        _versions.Current(ChildId).Should().Be(1);
        await _eventBus.Received(1).PublishAsync(
            Arg.Is<ImplicitRoleSet>(e => e.ScopeId == ChildId && e.RoleId == Viewer.Id && e.PreviousRoleId == null && e.UserId == CallerId),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Set_Replacing_PublishesThePreviousRole()
    {
        GivenSystemAdmin();
        GivenCurrent(Viewer.Id);

        var result = await _sut.SetImplicitRoleAsync(ScopeLevelKeys.Tenant, ChildId, Editor.Id);

        result.Success.Should().BeTrue(result.Message);
        await _eventBus.Received(1).PublishAsync(
            Arg.Is<ImplicitRoleSet>(e => e.RoleId == Editor.Id && e.PreviousRoleId == Viewer.Id), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Set_TheRoleItHas_NothingSavedNoEventNoBump()
    {
        GivenSystemAdmin();
        GivenCurrent(Viewer.Id);

        var result = await _sut.SetImplicitRoleAsync(ScopeLevelKeys.Tenant, ChildId, Viewer.Id);

        result.Success.Should().BeTrue();
        result.Data!.RoleId.Should().Be(Viewer.Id);
        await _implicitRoles.DidNotReceiveWithAnyArgs().SetAsync(default!);
        await _eventBus.DidNotReceiveWithAnyArgs().PublishAsync<ImplicitRoleSet>(default!);
        _versions.Current(ChildId).Should().Be(0);
    }

    [Fact]
    public async Task Clear_ClearsBumpsAndPublishes()
    {
        GivenSystemAdmin();
        GivenCurrent(Viewer.Id);

        var result = await _sut.SetImplicitRoleAsync(ScopeLevelKeys.Tenant, ChildId, null);

        result.Success.Should().BeTrue(result.Message);
        result.Data.Should().BeNull();
        await _implicitRoles.Received(1).ClearAsync(PermissionServiceKit.Tenant(ChildId), Arg.Any<CancellationToken>());
        _versions.Current(ChildId).Should().Be(1);
        await _eventBus.Received(1).PublishAsync(
            Arg.Is<ImplicitRoleCleared>(e => e.ScopeId == ChildId && e.PreviousRoleId == Viewer.Id), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Clear_WhenItHasNone_NothingHappens()
    {
        GivenSystemAdmin();

        var result = await _sut.SetImplicitRoleAsync(ScopeLevelKeys.Tenant, ChildId, null);

        result.Success.Should().BeTrue();
        await _implicitRoles.DidNotReceiveWithAnyArgs().ClearAsync(default);
        await _eventBus.DidNotReceiveWithAnyArgs().PublishAsync<ImplicitRoleCleared>(default!);
    }

    [Fact]
    public async Task Get_ReturnsTheRoleWithItsParent()
    {
        GivenSystemAdmin();
        GivenCurrent(Viewer.Id);

        var result = await _sut.GetImplicitRoleAsync(ScopeLevelKeys.Tenant, ChildId);

        result.Success.Should().BeTrue();
        result.Data!.RoleName.Should().Be("Viewer");
        result.Data.ParentLevelKey.Should().Be(ScopeLevelKeys.Tenant);
        result.Data.ParentScopeId.Should().Be(ParentId);
    }

    private void GivenSystemAdmin()
        => _permissions.IsSystemAdminAsync(CallerId, Arg.Any<CancellationToken>()).Returns(true);

    private void GivenCurrent(Guid roleId)
        => _implicitRoles.GetAsync(PermissionServiceKit.Tenant(ChildId), Arg.Any<CancellationToken>())
            .Returns(new ScopeImplicitRoleDto(PermissionServiceKit.TenantLevelId, ChildId, PermissionServiceKit.TenantLevelId, ParentId, roleId));
}
