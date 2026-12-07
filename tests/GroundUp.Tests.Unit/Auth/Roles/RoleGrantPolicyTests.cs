using FluentAssertions;
using GroundUp.Auth.Core;
using GroundUp.Auth.Core.Dtos;
using GroundUp.Auth.Core.Enums;
using GroundUp.Auth.Data.Abstractions;
using GroundUp.Auth.Services;
using GroundUp.Auth.Services.Roles;
using GroundUp.Core.Abstractions;
using GroundUp.Core.Results;
using GroundUp.Tests.Unit.Auth.TestHelpers;
using NSubstitute;

namespace GroundUp.Tests.Unit.Auth.Roles;

/// <summary>
/// GU-68 Requirement 3.2: who may grant or remove each kind of role, and the application rule hook.
/// </summary>
public sealed class RoleGrantPolicyTests
{
    private static readonly Guid TenantA = Guid.NewGuid();
    private static readonly Guid TenantB = Guid.NewGuid();
    private static readonly Guid CallerId = Guid.NewGuid();
    private static readonly Guid TargetId = Guid.NewGuid();

    private static readonly RoleDto SuperAdminRole =
        new(Guid.NewGuid(), AuthRoleNames.SystemAdmin, null, RoleType.System, AuthRoleNames.SystemTenantId, true);
    private static readonly RoleDto TenantAdminRole =
        new(Guid.NewGuid(), AuthRoleNames.TenantAdmin, null, RoleType.Application, TenantA, true);
    private static readonly RoleDto EditorRole =
        new(Guid.NewGuid(), "Editor", null, RoleType.Application, TenantA, false);

    private readonly IUserRoleRepository _userRoles = Substitute.For<IUserRoleRepository>();
    private readonly IRoleRepository _roles = GroundUp.Tests.Unit.Auth.TestHelpers.RoleRepositoryStubs.WithoutGrants()
        .WithScopedRoles(SuperAdminRole, TenantAdminRole, EditorRole);
    private readonly IPermissionService _permissions = Substitute.For<IPermissionService>();
    private readonly ITenantContext _tenantContext = Substitute.For<ITenantContext>();
    private readonly List<IRoleAssignmentRule> _rules = [];

    public RoleGrantPolicyTests()
    {
        _tenantContext.TenantId.Returns(TenantA);
        _userRoles.GetByUserIdForTenantAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(OperationResult<List<UserRoleDto>>.Ok([]));
    }

    public enum Caller { SuperAdmin, TenantAdmin, TenantAdminOfOtherTenant, AssignPermission, AssignPermissionInOtherContext, Nobody }

    public enum Kind { SuperAdmin, TenantAdmin, Other }

    /// <summary>The whole matrix, for both assign and remove (the rules are the same).</summary>
    public static IEnumerable<object[]> Matrix()
    {
        var allowed = new Dictionary<Kind, Caller[]>
        {
            [Kind.SuperAdmin] = [Caller.SuperAdmin],
            [Kind.TenantAdmin] = [Caller.SuperAdmin, Caller.TenantAdmin],
            [Kind.Other] = [Caller.SuperAdmin, Caller.TenantAdmin, Caller.AssignPermission]
        };

        foreach (var change in new[] { RoleChange.Assign, RoleChange.Remove })
        foreach (var kind in Enum.GetValues<Kind>())
        foreach (var caller in Enum.GetValues<Caller>())
        {
            yield return [caller, kind, change, allowed[kind].Contains(caller)];
        }
    }

    [Theory]
    [MemberData(nameof(Matrix))]
    public async Task CheckAsync_Matrix(Caller caller, Kind kind, RoleChange change, bool expectedAllowed)
    {
        GivenCaller(caller);

        var result = await CreateSut().CheckAsync(CallerId, TargetId, RoleFor(kind), change, RoleAssignmentSource.Manual);

        result.Success.Should().Be(expectedAllowed);
        if (!expectedAllowed)
        {
            result.StatusCode.Should().Be(403);
            result.ErrorCode.Should().Be(GroundUp.Core.ErrorCodes.Forbidden);
        }
    }

    [Fact]
    public async Task CheckAsync_TenantAdminWithFullPermissions_CannotGrantSuperAdmin()
    {
        // A TenantAdmin passes every permission check in their tenant; the SuperAdmin rule must not rely on it
        GivenCaller(Caller.TenantAdmin);
        _permissions.HasPermissionAsync(CallerId, Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(true);
        _permissions.HasPermissionAtScopeAsync(CallerId, Arg.Any<string>(), Arg.Any<GroundUp.Core.Scopes.ScopeRef>(), Arg.Any<CancellationToken>()).Returns(true);

        var result = await CreateSut().CheckAsync(CallerId, TargetId, SuperAdminRole, RoleChange.Assign, RoleAssignmentSource.Manual);

        result.StatusCode.Should().Be(403);
    }

    [Fact]
    public async Task CheckAsync_AssignPermissionHolder_CannotGrantTenantAdmin()
    {
        GivenCaller(Caller.AssignPermission);

        var result = await CreateSut().CheckAsync(CallerId, TargetId, TenantAdminRole, RoleChange.Assign, RoleAssignmentSource.Manual);

        result.StatusCode.Should().Be(403);
    }

    [Fact]
    public async Task CheckAsync_NoCaller_Refused()
    {
        var result = await CreateSut().CheckAsync(Guid.Empty, TargetId, EditorRole, RoleChange.Assign, RoleAssignmentSource.Manual);

        result.StatusCode.Should().Be(403);
    }

    [Fact]
    public async Task CheckAsync_AppRuleRefuses_ReturnsItsFailure()
    {
        GivenCaller(Caller.TenantAdmin);
        var rule = Substitute.For<IRoleAssignmentRule>();
        rule.EvaluateAsync(Arg.Any<RoleAssignmentContext>(), Arg.Any<CancellationToken>())
            .Returns(OperationResult.Forbidden("No self-assignment."));
        _rules.Add(rule);

        var result = await CreateSut().CheckAsync(CallerId, TargetId, EditorRole, RoleChange.Assign, RoleAssignmentSource.Invitation);

        result.Message.Should().Be("No self-assignment.");
        await rule.Received(1).EvaluateAsync(
            new RoleAssignmentContext(CallerId, TargetId, EditorRole, TenantA, RoleChange.Assign, RoleAssignmentSource.Invitation, GroundUp.Tests.Unit.Auth.TestHelpers.PermissionServiceKit.Tenant(TenantA)),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CheckAsync_RulesRunInOrder_FirstRefusalWins()
    {
        GivenCaller(Caller.TenantAdmin);
        var first = Substitute.For<IRoleAssignmentRule>();
        var second = Substitute.For<IRoleAssignmentRule>();
        first.EvaluateAsync(default!, default).ReturnsForAnyArgs(OperationResult.Forbidden("first"));
        second.EvaluateAsync(default!, default).ReturnsForAnyArgs(OperationResult.Ok());
        _rules.Add(first);
        _rules.Add(second);

        var result = await CreateSut().CheckAsync(CallerId, TargetId, EditorRole, RoleChange.Remove, RoleAssignmentSource.Manual);

        result.Message.Should().Be("first");
        await second.DidNotReceiveWithAnyArgs().EvaluateAsync(default!, default);
    }

    [Fact]
    public async Task CheckAsync_BuiltInRuleRefuses_AppRulesDoNotRun()
    {
        GivenCaller(Caller.Nobody);
        var rule = Substitute.For<IRoleAssignmentRule>();
        _rules.Add(rule);

        await CreateSut().CheckAsync(CallerId, TargetId, EditorRole, RoleChange.Assign, RoleAssignmentSource.Manual);

        await rule.DidNotReceiveWithAnyArgs().EvaluateAsync(default!, default);
    }

    private RoleGrantPolicy CreateSut() => new(_userRoles, _roles, _permissions, ScopeStubs.Chains(), ScopeStubs.Registry(), _rules);

    // ── Escalation guard (GU-96) ──────────────────────────────────

    [Fact]
    public async Task CheckAsync_AssignHolderHoldsEveryPermissionOfTheRole_Allowed()
    {
        GivenCaller(Caller.AssignPermission);
        GivenRoleGrants(EditorRole, "docs.read", "docs.write");
        GivenCallerHolds("docs.read", "docs.write", "other.read");

        (await CreateSut().CheckAsync(CallerId, TargetId, EditorRole, RoleChange.Assign, RoleAssignmentSource.Manual))
            .Success.Should().BeTrue();
    }

    [Fact]
    public async Task CheckAsync_AssignHolderLacksAPermissionOfTheRole_PermissionNotHeld()
    {
        GivenCaller(Caller.AssignPermission);
        GivenRoleGrants(EditorRole, "docs.write", "docs.read", "docs.delete");
        GivenCallerHolds("docs.read");

        var result = await CreateSut().CheckAsync(CallerId, TargetId, EditorRole, RoleChange.Assign, RoleAssignmentSource.Invitation);

        result.StatusCode.Should().Be(403);
        result.ErrorCode.Should().Be(AuthErrorCodes.PermissionNotHeld);
        result.Errors.Should().Equal("docs.delete", "docs.write");
        result.Message.Should().Contain("Editor");
    }

    [Fact]
    public async Task CheckAsync_AssignHolderRemovesARoleWithPermissionsTheyLack_Allowed()
    {
        GivenCaller(Caller.AssignPermission);
        GivenRoleGrants(EditorRole, "docs.delete");
        GivenCallerHolds();

        // Removing a role lifts only its Denies (GU-103); it has none here
        (await CreateSut().CheckAsync(CallerId, TargetId, EditorRole, RoleChange.Remove, RoleAssignmentSource.Manual))
            .Success.Should().BeTrue();
    }

    [Fact]
    public async Task CheckAsync_AssignHolderRemovesARoleThatDeniesAKeyTheyLack_PermissionNotHeld()
    {
        GivenCaller(Caller.AssignPermission);
        _roles.GetPermissionGrantsAsync(EditorRole.Id, Arg.Any<CancellationToken>())
            .Returns(OperationResult<List<RoleGrantDto>>.Ok([
                new RoleGrantDto("docs.read", Guid.NewGuid(), "Readers"),
                new RoleGrantDto("billing.view", Guid.NewGuid(), "Limits", PermissionEffect.Deny)]));
        GivenCallerHolds("docs.read");

        var result = await CreateSut().CheckAsync(CallerId, TargetId, EditorRole, RoleChange.Remove, RoleAssignmentSource.Manual);

        result.ErrorCode.Should().Be(AuthErrorCodes.PermissionNotHeld);
        result.Errors.Should().Equal("billing.view");
        result.Message.Should().Contain("denies");
    }

    [Fact]
    public async Task CheckAsync_AssignHolderGrantsARoleThatDeniesAKeyTheyLack_Allowed()
    {
        GivenCaller(Caller.AssignPermission);
        _roles.GetPermissionGrantsAsync(EditorRole.Id, Arg.Any<CancellationToken>())
            .Returns(OperationResult<List<RoleGrantDto>>.Ok([
                new RoleGrantDto("docs.read", Guid.NewGuid(), "Readers"),
                new RoleGrantDto("billing.view", Guid.NewGuid(), "Limits", PermissionEffect.Deny)]));
        GivenCallerHolds("docs.read");

        (await CreateSut().CheckAsync(CallerId, TargetId, EditorRole, RoleChange.Assign, RoleAssignmentSource.Manual))
            .Success.Should().BeTrue("a Deny restricts and needs no hold");
    }

    [Theory]
    [InlineData(Caller.SuperAdmin)]
    [InlineData(Caller.TenantAdmin)]
    public async Task CheckAsync_Admin_NotChecked(Caller caller)
    {
        GivenCaller(caller);
        GivenRoleGrants(EditorRole, "docs.delete");

        (await CreateSut().CheckAsync(CallerId, TargetId, EditorRole, RoleChange.Assign, RoleAssignmentSource.Manual))
            .Success.Should().BeTrue();
        await _roles.DidNotReceiveWithAnyArgs().GetPermissionGrantsAsync(default, default);
    }

    [Fact]
    public async Task CheckAsync_RolePermissionsCannotBeRead_Refused()
    {
        GivenCaller(Caller.AssignPermission);
        _roles.GetPermissionGrantsAsync(EditorRole.Id, Arg.Any<CancellationToken>())
            .Returns(OperationResult<List<RoleGrantDto>>.Fail("db down", 500));

        (await CreateSut().CheckAsync(CallerId, TargetId, EditorRole, RoleChange.Assign, RoleAssignmentSource.Manual))
            .StatusCode.Should().Be(403);
    }

    [Fact]
    public async Task CheckAsync_GuardRefuses_AppRulesDoNotRun()
    {
        GivenCaller(Caller.AssignPermission);
        GivenRoleGrants(EditorRole, "docs.delete");
        GivenCallerHolds();
        var rule = Substitute.For<IRoleAssignmentRule>();
        _rules.Add(rule);

        await CreateSut().CheckAsync(CallerId, TargetId, EditorRole, RoleChange.Assign, RoleAssignmentSource.Manual);

        await rule.DidNotReceiveWithAnyArgs().EvaluateAsync(default!, default);
    }

    // ── Scopes (GU-105 design §5.3) ───────────────────────────────

    private static readonly Guid ChildOfA = Guid.NewGuid();
    private static readonly RoleDto ChildEditor = new(Guid.NewGuid(), "Child editor", null, RoleType.Application, ChildOfA, false);

    private RoleGrantPolicy CreateSutWithChild()
        => new(_userRoles, _roles.WithScopedRoles(SuperAdminRole, TenantAdminRole, EditorRole, ChildEditor), _permissions,
            ScopeStubs.Chains(new Dictionary<Guid, Guid> { [ChildOfA] = TenantA }), ScopeStubs.Registry(), _rules);

    [Fact]
    public async Task CheckAsync_RoleNotVisibleAtTheScope_NotFound()
    {
        GivenCaller(Caller.SuperAdmin);
        var foreign = EditorRole with { Id = Guid.NewGuid(), TenantId = TenantB };

        var result = await CreateSut().CheckAsync(CallerId, TargetId, foreign, PermissionServiceKit.Tenant(TenantA), RoleChange.Assign, RoleAssignmentSource.Manual);

        result.StatusCode.Should().Be(404);
    }

    [Fact]
    public async Task CheckAsync_TenantRoleAtSystem_NotAssignableHere()
    {
        GivenCaller(Caller.SuperAdmin);

        var result = await CreateSut().CheckAsync(CallerId, TargetId, TenantAdminRole, PermissionServiceKit.SystemScope, RoleChange.Assign, RoleAssignmentSource.Manual);

        result.StatusCode.Should().Be(400);
        result.ErrorCode.Should().Be(AuthErrorCodes.RoleNotAssignableHere);
    }

    [Fact]
    public async Task CheckAsync_ParentTenantAdmin_MayGrantTheChildsAdminAndRoles()
    {
        GivenTenantAdminOf(TenantA);
        var sut = CreateSutWithChild();
        var child = PermissionServiceKit.Tenant(ChildOfA);

        (await sut.CheckAsync(CallerId, TargetId, ChildEditor, child, RoleChange.Assign, RoleAssignmentSource.Manual)).Success.Should().BeTrue();
        (await sut.CheckAsync(CallerId, TargetId, TenantAdminRole, child, RoleChange.Assign, RoleAssignmentSource.Manual)).Success.Should().BeTrue();
    }

    [Fact]
    public async Task CheckAsync_ChildTenantAdmin_CannotGrantAtTheParent()
    {
        GivenTenantAdminOf(ChildOfA);

        var result = await CreateSutWithChild().CheckAsync(
            CallerId, TargetId, EditorRole, PermissionServiceKit.Tenant(TenantA), RoleChange.Assign, RoleAssignmentSource.Manual);

        result.StatusCode.Should().Be(403);
    }

    [Fact]
    public async Task CheckAsync_AssignRightAtTheParent_WithoutManageBelow_CannotGrantInTheChild()
    {
        // GU-105: a right held above counts below only with auth.scopes.manage-below there
        ScopeStubs.GivenAssignRight(_permissions, CallerId, TenantA);

        var result = await CreateSutWithChild().CheckAsync(
            CallerId, TargetId, ChildEditor, PermissionServiceKit.Tenant(ChildOfA), RoleChange.Assign, RoleAssignmentSource.Manual);

        result.StatusCode.Should().Be(403);
    }

    [Fact]
    public async Task CheckAsync_AssignRightAndManageBelowAtTheParent_GrantsInTheChild_HoldCheckedAtTheParent()
    {
        ScopeStubs.GivenAssignRight(_permissions, CallerId, TenantA);
        ScopeStubs.GivenManageBelow(_permissions, CallerId, TenantA);
        GivenRoleGrants(ChildEditor, "docs.read");
        GivenCallerHolds("docs.read");

        var result = await CreateSutWithChild().CheckAsync(
            CallerId, TargetId, ChildEditor, PermissionServiceKit.Tenant(ChildOfA), RoleChange.Assign, RoleAssignmentSource.Manual);

        result.Success.Should().BeTrue();
        await _permissions.Received(1).GetEffectivePermissionsAsync(CallerId, PermissionServiceKit.Tenant(TenantA), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CheckAsync_AssignRightAtTheChild_CannotGrantAtTheParent()
    {
        ScopeStubs.GivenAssignRight(_permissions, CallerId, ChildOfA);

        var result = await CreateSutWithChild().CheckAsync(
            CallerId, TargetId, EditorRole, PermissionServiceKit.Tenant(TenantA), RoleChange.Assign, RoleAssignmentSource.Manual);

        result.StatusCode.Should().Be(403);
    }

    private void GivenRoleGrants(RoleDto role, params string[] keys)
        => _roles.GetPermissionGrantsAsync(role.Id, Arg.Any<CancellationToken>())
            .Returns(OperationResult<List<RoleGrantDto>>.Ok(keys.Select(k => new RoleGrantDto(k, Guid.NewGuid(), "Policy")).ToList()));

    private void GivenCallerHolds(params string[] keys) => ScopeStubs.GivenHolds(_permissions, CallerId, keys);

    private static RoleDto RoleFor(Kind kind) => kind switch
    {
        Kind.SuperAdmin => SuperAdminRole,
        Kind.TenantAdmin => TenantAdminRole,
        _ => EditorRole
    };

    private void GivenCaller(Caller caller)
    {
        switch (caller)
        {
            case Caller.SuperAdmin:
                _permissions.IsSystemAdminAsync(CallerId, Arg.Any<CancellationToken>()).Returns(true);
                break;
            case Caller.TenantAdmin:
                GivenTenantAdminOf(TenantA);
                break;
            case Caller.TenantAdminOfOtherTenant:
                GivenTenantAdminOf(TenantB);
                break;
            case Caller.AssignPermission:
                ScopeStubs.GivenAssignRight(_permissions, CallerId, TenantA);
                break;
            case Caller.AssignPermissionInOtherContext:
                // Holds the permission, but in another tenant than the role's (not in its chain)
                ScopeStubs.GivenAssignRight(_permissions, CallerId, TenantB);
                break;
        }
    }

    private void GivenTenantAdminOf(Guid tenantId) => ScopeStubs.GivenAdminAt(_userRoles, CallerId, tenantId);
}
