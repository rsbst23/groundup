using FluentAssertions;
using GroundUp.Auth.Core.Dtos;
using GroundUp.Auth.Core.Enums;
using GroundUp.Auth.Data.Abstractions;
using GroundUp.Auth.Services.Roles;
using GroundUp.Core.Results;
using GroundUp.Core.Scopes;
using GroundUp.Tests.Unit.Auth.TestHelpers;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace GroundUp.Tests.Unit.Auth.Roles;

/// <summary>
/// GU-68 Requirement 5.7 and GU-95 Requirement 5: the tenant's default role, given when joining the
/// default tenant. GU-105: a role owned by the tenant, a tenant above it or System (G1), given only to an
/// Active member of the tenant.
/// </summary>
public sealed class DefaultRoleAssignerTests
{
    private static readonly Guid UserId = Guid.NewGuid();
    private static readonly Guid TenantId = Guid.NewGuid();
    private static readonly Guid ParentId = Guid.NewGuid();
    private static readonly RoleDto Member = new(Guid.NewGuid(), "Member", null, RoleType.Application, TenantId, false);
    private static readonly RoleDto ParentRole = new(Guid.NewGuid(), "Auditor", null, RoleType.Application, ParentId, false);

    private readonly ITenantRepository _tenants = Substitute.For<ITenantRepository>();
    private readonly IRoleRepository _roles = Substitute.For<IRoleRepository>();
    private readonly IMembershipRepository _memberships = Substitute.For<IMembershipRepository>();
    private readonly IRoleGrantWriter _writer = Substitute.For<IRoleGrantWriter>();
    private readonly DefaultRoleAssigner _sut;

    public DefaultRoleAssignerTests()
    {
        _roles.WithScopedRoles(Member, ParentRole);
        GivenMembership(MembershipStatus.Active);
        _writer.GrantAsync(default, default, default, default, default, default)
            .ReturnsForAnyArgs(OperationResult<RoleGrantResult>.Ok(
                new RoleGrantResult(new UserRoleDto(Guid.NewGuid(), UserId, Member.Id, TenantId), Created: true)));
        var chains = ScopeStubs.Chains(new Dictionary<Guid, Guid> { [TenantId] = ParentId });
        _sut = new DefaultRoleAssigner(
            _tenants, _memberships, ScopeStubs.Registry(),
            new RoleGrantPolicy(Substitute.For<IUserRoleRepository>(), _roles, Substitute.For<GroundUp.Auth.Services.IPermissionService>(), chains, ScopeStubs.Registry(), []),
            _writer, NullLogger<DefaultRoleAssigner>.Instance);
    }

    [Fact]
    public async Task AssignAsync_TenantHasADefaultRole_GrantsItWithSourceDefaultRole()
    {
        GivenDefault(Member.Id);

        await _sut.AssignAsync(UserId, TenantId);

        await _writer.Received(1).GrantAsync(
            UserId, Member.Id, TenantId, RoleAssignmentSource.DefaultRole, false, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AssignAsync_NoDefaultRole_GrantsNothing()
    {
        _tenants.GetDefaultRoleIdAsync(TenantId, Arg.Any<CancellationToken>()).Returns(OperationResult<Guid?>.Ok(null));

        await _sut.AssignAsync(UserId, TenantId);

        await _writer.DidNotReceiveWithAnyArgs().GrantAsync(default, default, default, default, default, default);
    }

    [Fact]
    public async Task AssignAsync_UnknownTenant_GrantsNothing()
    {
        _tenants.GetDefaultRoleIdAsync(TenantId, Arg.Any<CancellationToken>()).Returns(OperationResult<Guid?>.NotFound());

        await _sut.AssignAsync(UserId, TenantId);

        await _writer.DidNotReceiveWithAnyArgs().GrantAsync(default, default, default, default, default, default);
    }

    [Fact]
    public async Task AssignAsync_DefaultRoleOfAnotherTenant_Skipped()
    {
        var foreign = Member with { Id = Guid.NewGuid(), TenantId = Guid.NewGuid() };
        _roles.WithScopedRoles(Member, ParentRole, foreign);
        GivenDefault(foreign.Id);

        await _sut.AssignAsync(UserId, TenantId);

        await _writer.DidNotReceiveWithAnyArgs().GrantAsync(default, default, default, default, default, default);
    }

    [Fact]
    public async Task AssignAsync_DefaultRoleMissing_Skipped()
    {
        GivenDefault(Guid.NewGuid());

        await _sut.AssignAsync(UserId, TenantId);

        await _writer.DidNotReceiveWithAnyArgs().GrantAsync(default, default, default, default, default, default);
    }

    [Fact]
    public async Task AssignAsync_ReadFails_GrantsNothingAndDoesNotThrow()
    {
        _tenants.GetDefaultRoleIdAsync(TenantId, Arg.Any<CancellationToken>())
            .Returns<Task<OperationResult<Guid?>>>(_ => throw new InvalidOperationException("db down"));

        var act = () => _sut.AssignAsync(UserId, TenantId);

        await act.Should().NotThrowAsync();
        await _writer.DidNotReceiveWithAnyArgs().GrantAsync(default, default, default, default, default, default);
    }

    [Fact]
    public async Task AssignAsync_GrantFails_DoesNotThrow()
    {
        GivenDefault(Member.Id);
        _writer.GrantAsync(default, default, default, default, default, default)
            .ReturnsForAnyArgs(OperationResult<RoleGrantResult>.Fail("nope", 409));

        var act = () => _sut.AssignAsync(UserId, TenantId);

        await act.Should().NotThrowAsync();
    }

    private void GivenDefault(Guid roleId)
        => _tenants.GetDefaultRoleIdAsync(TenantId, Arg.Any<CancellationToken>()).Returns(OperationResult<Guid?>.Ok(roleId));

    [Fact]
    public async Task AssignAsync_DefaultRoleOwnedByTheParentTenant_Granted()
    {
        // G1: the parent's role can be the child's default role
        GivenDefault(ParentRole.Id);

        await _sut.AssignAsync(UserId, TenantId);

        await _writer.Received(1).GrantAsync(
            UserId, ParentRole.Id, TenantId, RoleAssignmentSource.DefaultRole, false, Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(MembershipStatus.Pending)]
    [InlineData(MembershipStatus.Inactive)]
    public async Task AssignAsync_NotAnActiveMember_GrantsNothing(MembershipStatus status)
    {
        GivenDefault(Member.Id);
        GivenMembership(status);

        await _sut.AssignAsync(UserId, TenantId);

        await _writer.DidNotReceiveWithAnyArgs().GrantAsync(default, default, default, default, default, default);
    }

    private void GivenMembership(MembershipStatus status)
        => _memberships.GetAsync(UserId, Arg.Is<ScopeRef>(s => s.ScopeId == TenantId), Arg.Any<CancellationToken>())
            .Returns(OperationResult<MembershipDto>.Ok(new MembershipDto(Guid.NewGuid(), UserId, PermissionServiceKit.TenantLevelId, TenantId, null, null, status)));
}