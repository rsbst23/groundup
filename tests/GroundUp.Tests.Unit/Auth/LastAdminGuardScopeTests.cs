using FluentAssertions;
using GroundUp.Auth.Core;
using GroundUp.Auth.Core.Dtos;
using GroundUp.Auth.Data.Abstractions;
using GroundUp.Auth.Services;
using GroundUp.Core.Results;
using GroundUp.Tests.Unit.Auth.TestHelpers;
using NSubstitute;

namespace GroundUp.Tests.Unit.Auth;

/// <summary>
/// GU-105 design §5.3: the last-admin guard applies to top-level tenants only. Below them an Admin
/// above can always assign a new one, so the last Tenant Admin of a child tenant may be removed or leave.
/// </summary>
public sealed class LastAdminGuardScopeTests
{
    private static readonly Guid Parent = Guid.NewGuid();
    private static readonly Guid Child = Guid.NewGuid();
    private static readonly Guid OnlyAdmin = Guid.NewGuid();

    private readonly IUserRoleRepository _userRoles = Substitute.For<IUserRoleRepository>();
    private readonly LastAdminGuard _sut;

    public LastAdminGuardScopeTests()
    {
        foreach (var tenant in new[] { Parent, Child })
        {
            _userRoles.GetTenantAdminHoldersAsync(tenant, Arg.Any<CancellationToken>())
                .Returns(OperationResult<List<UserRoleDto>>.Ok([new UserRoleDto(Guid.NewGuid(), OnlyAdmin, Guid.NewGuid(), tenant, AuthRoleNames.TenantAdmin)]));
        }

        _sut = new LastAdminGuard(_userRoles, ScopeStubs.Chains(new Dictionary<Guid, Guid> { [Child] = Parent }), ScopeStubs.Registry());
    }

    [Fact]
    public async Task TopLevelTenant_LastAdmin_CannotBeRemovedOrLeave()
    {
        (await _sut.CanRemoveTenantAdminAsync(OnlyAdmin, Parent)).ErrorCode.Should().Be(AuthErrorCodes.LastAdmin);
        (await _sut.CanLeaveTenantAsync(OnlyAdmin, Parent)).ErrorCode.Should().Be(AuthErrorCodes.LastAdmin);
    }

    [Fact]
    public async Task ChildTenant_LastAdmin_MayBeRemovedAndLeave()
    {
        (await _sut.CanRemoveTenantAdminAsync(OnlyAdmin, Child)).Success.Should().BeTrue();
        (await _sut.CanLeaveTenantAsync(OnlyAdmin, Child)).Success.Should().BeTrue();
        await _userRoles.DidNotReceive().GetTenantAdminHoldersAsync(Child, Arg.Any<CancellationToken>());
    }

    // ── CanLeaveScopeAsync (GU-105 task 9) ────────────────────────

    [Fact]
    public async Task CanLeaveScope_TopLevelTenant_LastAdminRefused_ChildAllowed()
    {
        (await _sut.CanLeaveScopeAsync(OnlyAdmin, ScopeStubs.ChainOf(Parent))).ErrorCode.Should().Be(AuthErrorCodes.LastAdmin);
        (await _sut.CanLeaveScopeAsync(OnlyAdmin, ScopeStubs.ChainOf(Child, new Dictionary<Guid, Guid> { [Child] = Parent })))
            .Success.Should().BeTrue();
    }

    [Fact]
    public async Task CanLeaveScope_System_LastSystemAdminRefused()
    {
        var systemAdminRoleId = Guid.NewGuid();
        _userRoles.GetScopedGrantsAsync(OnlyAdmin, Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(OperationResult<List<ScopedGrantDto>>.Ok([
                new ScopedGrantDto(PermissionServiceKit.SystemLevelId, GroundUp.Core.Scopes.ScopeIds.System, systemAdminRoleId,
                    AuthRoleNames.SystemAdmin, true, PermissionServiceKit.SystemLevelId, null, null, null, null)
            ]));
        _userRoles.GetActiveHolderIdsAsync(systemAdminRoleId, Arg.Any<CancellationToken>())
            .Returns(OperationResult<List<Guid>>.Ok([OnlyAdmin]));

        (await _sut.CanLeaveScopeAsync(OnlyAdmin, ScopeStubs.ChainOf(GroundUp.Core.Scopes.ScopeIds.System)))
            .ErrorCode.Should().Be(AuthErrorCodes.LastSuperAdmin);
    }

    [Fact]
    public async Task CanLeaveScope_SystemMemberWithoutSystemAdmin_Allowed()
    {
        _userRoles.GetScopedGrantsAsync(OnlyAdmin, Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(OperationResult<List<ScopedGrantDto>>.Ok([]));

        (await _sut.CanLeaveScopeAsync(OnlyAdmin, ScopeStubs.ChainOf(GroundUp.Core.Scopes.ScopeIds.System))).Success.Should().BeTrue();
    }
}