using GroundUp.Auth.Core;
using GroundUp.Auth.Core.Dtos;
using GroundUp.Auth.Core.Enums;
using GroundUp.Auth.Data.Abstractions;
using GroundUp.Core.Abstractions;
using GroundUp.Core.Results;
using GroundUp.Core.Scopes;

namespace GroundUp.Auth.Services.Roles;

/// <summary>
/// Decides whether a user may grant or remove a role at a scope (GU-68 Requirement 3.2, GU-105 design
/// §5.3):
/// <list type="number">
///   <item>The role must be visible at the scope S (owned at S or above) and assignable at S's level:
///   404 when it is not visible, 400 <c>ROLE_NOT_ASSIGNABLE_HERE</c> for another level.</item>
///   <item>Who may: the System Admin role only a System Admin; a level's built-in Admin role a System
///   Admin or a holder of a built-in Admin role anywhere in S's chain; any other role also a holder of
///   <c>auth.roles.assign</c> at S, or at an ancestor A together with <c>auth.scopes.manage-below</c>.</item>
///   <item>A holder of <c>auth.roles.assign</c> must hold the role's Allow keys at A (and, on removal,
///   be able to lift its Denies there), GU-96 and GU-103; otherwise 403 <c>PERMISSION_NOT_HELD</c>.
///   Admins pass.</item>
///   <item>Then every registered <see cref="IRoleAssignmentRule"/>.</item>
/// </list>
/// The Admin rules read the caller's built-in Admin roles directly, by flag, not through a permission:
/// a Tenant Admin passes every permission check in their tenant, so a permission-based rule could not
/// keep System Admin away from Tenant Admins. Membership of the person receiving the role is checked
/// by the caller (<see cref="UserRoleService"/>), not here.
/// </summary>
internal sealed class RoleGrantPolicy
{
    private readonly IUserRoleRepository _userRoleRepository;
    private readonly IRoleRepository _roleRepository;
    private readonly IPermissionService _permissionService;
    private readonly IScopeChainService _chains;
    private readonly IScopeLevelRegistry _levels;
    private readonly PermissionHoldGuard _holdGuard;
    private readonly ScopeRightFinder _rightFinder;
    private readonly IEnumerable<IRoleAssignmentRule> _rules;

    public RoleGrantPolicy(
        IUserRoleRepository userRoleRepository,
        IRoleRepository roleRepository,
        IPermissionService permissionService,
        IScopeChainService chains,
        IScopeLevelRegistry levels,
        IEnumerable<IRoleAssignmentRule> rules)
    {
        _userRoleRepository = userRoleRepository;
        _roleRepository = roleRepository;
        _permissionService = permissionService;
        _chains = chains;
        _levels = levels;
        _holdGuard = new PermissionHoldGuard(permissionService);
        _rightFinder = new ScopeRightFinder(permissionService);
        _rules = rules;
    }

    /// <summary>
    /// As <see cref="CheckAsync(Guid, Guid, RoleDto, ScopeRef, RoleChange, RoleAssignmentSource, CancellationToken)"/>
    /// at the role's tenant (the bridge's <see cref="RoleDto.TenantId"/>: the tenant the role is used in,
    /// or the System scope for System Admin). For callers that still work with tenant ids.
    /// </summary>
    public async Task<OperationResult> CheckAsync(
        Guid callerUserId,
        Guid targetUserId,
        RoleDto role,
        RoleChange change,
        RoleAssignmentSource source,
        CancellationToken cancellationToken = default)
    {
        var scope = await AuthScopeRefs.ForTenantAsync(_levels, role.TenantId, cancellationToken);
        return scope is { } s
            ? await CheckAsync(callerUserId, targetUserId, role, s, change, source, cancellationToken)
            : OperationResult.Forbidden("You do not have permission to grant or remove this role.");
    }

    /// <summary>
    /// A role that can be given at <paramref name="scope"/> (GU-105 G1): visible there (owned at the
    /// scope or above it, so a parent's or a System-owned role qualifies) and assignable at its level.
    /// For invitations, join links and the default role, which offer a role before anyone holds it.
    /// </summary>
    /// <param name="roleId">The role.</param>
    /// <param name="scope">Where it would be assigned.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>
    /// The role, with <see cref="RoleDto.TenantId"/> set to <paramref name="scope"/> (where it is used);
    /// 404 when it is not visible there or the scope is unknown; 400 <c>ROLE_NOT_ASSIGNABLE_HERE</c> for another level.
    /// </returns>
    public async Task<OperationResult<RoleDto>> FindAssignableAsync(Guid roleId, ScopeRef scope, CancellationToken cancellationToken = default)
    {
        var chain = await _chains.GetChainAsync(scope, cancellationToken);
        var scoped = chain is null ? null : await _roleRepository.GetAtAsync(roleId, chain, cancellationToken);
        if (scoped is not { Success: true, Data: not null })
        {
            return OperationResult<RoleDto>.NotFound("Role not found.");
        }

        var role = scoped.Data;
        if (role.AssignableLevelKey != chain!.Scope.LevelKey)
        {
            return OperationResult<RoleDto>.Fail(
                $"The role '{role.Name}' is assigned at the {role.AssignableLevelKey} level, not here.",
                400, AuthErrorCodes.RoleNotAssignableHere);
        }

        return OperationResult<RoleDto>.Ok(new RoleDto(role.Id, role.Name, role.Description, role.RoleType, scope.ScopeId, role.IsBuiltIn));
    }

    /// <summary>
    /// The scope a caller targets: the current one, or one they name at or below it (<see cref="ScopeTargets"/>).
    /// </summary>
    public Task<OperationResult<ScopeChain>> ResolveTargetAsync(
        ScopeTargetDto? target, ICurrentScope currentScope, CancellationToken cancellationToken = default)
        => ScopeTargets.ResolveAsync(target, currentScope, _chains, _levels, cancellationToken);

    /// <summary>
    /// A role visible on <paramref name="chain"/> (owned at its scope or above), with
    /// <see cref="RoleDto.TenantId"/> set to the chain's scope; whether it may be assigned there is
    /// <see cref="CheckAsync(Guid, Guid, RoleDto, ScopeRef, RoleChange, RoleAssignmentSource, CancellationToken)"/>'s question.
    /// </summary>
    public async Task<OperationResult<RoleDto>> FindVisibleAsync(Guid roleId, ScopeChain chain, CancellationToken cancellationToken = default)
    {
        var scoped = await _roleRepository.GetAtAsync(roleId, chain, cancellationToken);
        if (scoped is not { Success: true, Data: not null })
        {
            return OperationResult<RoleDto>.NotFound("Role not found.");
        }

        var role = scoped.Data;
        return OperationResult<RoleDto>.Ok(
            new RoleDto(role.Id, role.Name, role.Description, role.RoleType, chain.Scope.Scope.ScopeId, role.IsBuiltIn));
    }

    /// <summary>
    /// <see cref="FindAssignableAsync(Guid, ScopeRef, CancellationToken)"/> at a tenant.
    /// </summary>
    public async Task<OperationResult<RoleDto>> FindAssignableInTenantAsync(Guid roleId, Guid tenantId, CancellationToken cancellationToken = default)
        => await AuthScopeRefs.ForTenantAsync(_levels, tenantId, cancellationToken) is { } scope
            ? await FindAssignableAsync(roleId, scope, cancellationToken)
            : OperationResult<RoleDto>.NotFound("Role not found.");

    /// <summary>
    /// Checks the built-in rules at <paramref name="scope"/>, then every registered <see cref="IRoleAssignmentRule"/>.
    /// </summary>
    /// <param name="callerUserId">Who is making the change.</param>
    /// <param name="targetUserId">Who receives or loses the role (<see cref="Guid.Empty"/> when not known yet).</param>
    /// <param name="role">The role.</param>
    /// <param name="scope">The scope the role is assigned at.</param>
    /// <param name="change">Assign or remove.</param>
    /// <param name="source">How the role is being granted.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Success; 404 or 400 for a role that cannot be assigned at the scope; or 403 with the reason.</returns>
    public async Task<OperationResult> CheckAsync(
        Guid callerUserId,
        Guid targetUserId,
        RoleDto role,
        ScopeRef scope,
        RoleChange change,
        RoleAssignmentSource source,
        CancellationToken cancellationToken = default)
    {
        if (callerUserId == Guid.Empty)
        {
            return OperationResult.Forbidden("Only a signed-in user can change roles.");
        }

        // 1. The role is visible at the scope and assignable at its level
        var chain = await _chains.GetChainAsync(scope, cancellationToken);
        if (chain is null)
        {
            return OperationResult.NotFound("Scope not found.");
        }

        var scoped = await _roleRepository.GetAtAsync(role.Id, chain, cancellationToken);
        if (!scoped.Success || scoped.Data is null)
        {
            return OperationResult.NotFound("Role not found.");
        }

        if (scoped.Data.AssignableLevelKey != chain.Scope.LevelKey)
        {
            return OperationResult.Fail(
                $"The role '{role.Name}' is assigned at the {scoped.Data.AssignableLevelKey} level, not here.",
                400, AuthErrorCodes.RoleNotAssignableHere);
        }

        // 2. Who may
        var kind = RoleKinds.Classify(scoped.Data);
        var isSystemAdmin = await _permissionService.IsSystemAdminAsync(callerUserId, cancellationToken);
        ScopeRef? assignRightAt = null;
        bool allowed;
        switch (kind)
        {
            case RoleKind.SystemAdmin:
                allowed = isSystemAdmin;
                break;
            case RoleKind.LevelAdmin:
                allowed = isSystemAdmin || await IsAdminInChainAsync(callerUserId, chain, cancellationToken);
                break;
            default:
                if (isSystemAdmin || await IsAdminInChainAsync(callerUserId, chain, cancellationToken))
                {
                    allowed = true;
                }
                else
                {
                    assignRightAt = await FindAssignRightAsync(callerUserId, chain, cancellationToken);
                    allowed = assignRightAt is not null;
                }

                break;
        }

        if (!allowed)
        {
            return OperationResult.Forbidden(kind switch
            {
                RoleKind.SystemAdmin => $"Only a {AuthRoleNames.SystemAdmin} can grant or remove the {AuthRoleNames.SystemAdmin} role.",
                RoleKind.LevelAdmin => $"Only a {role.Name} of this organization or one above it, or a {AuthRoleNames.SystemAdmin}, can grant or remove the {role.Name} role.",
                _ => "You do not have permission to grant or remove this role."
            });
        }

        // 3. GU-96: a holder of auth.roles.assign can only grant a role whose allowed permissions they all
        // hold. GU-103: removing a role lifts its Denies, so they must hold the denied keys too. Measured
        // where the right was found. Admins hold everything.
        if (assignRightAt is { } at)
        {
            var held = change == RoleChange.Assign
                ? await CheckCallerHoldsRolePermissionsAsync(callerUserId, role, at, cancellationToken)
                : await CheckCallerCanLiftRoleDeniesAsync(callerUserId, role, at, cancellationToken);
            if (!held.Success)
            {
                return held;
            }
        }

        // 4. Application rules
        var context = new RoleAssignmentContext(callerUserId, targetUserId, role, scope.ScopeId, change, source, scope);
        foreach (var rule in _rules)
        {
            var ruleResult = await rule.EvaluateAsync(context, cancellationToken);
            if (!ruleResult.Success)
            {
                return ruleResult;
            }
        }

        return OperationResult.Ok();
    }

    /// <summary>
    /// The caller holds a built-in Admin role at a scope of the chain: S or any ancestor, whatever the
    /// levels' inherit flags (an Admin above can always manage below). One query.
    /// </summary>
    private async Task<bool> IsAdminInChainAsync(Guid userId, ScopeChain chain, CancellationToken cancellationToken)
    {
        var grants = await _userRoleRepository.GetScopedGrantsAsync(
            userId, chain.Nodes.Select(n => n.Scope.ScopeId).ToList(), cancellationToken);
        return grants is { Success: true, Data: not null } && grants.Data.Any(g => g.IsBuiltIn);
    }

    /// <summary>
    /// Where the caller holds <c>auth.roles.assign</c> for S: at S, or at an ancestor together with
    /// <c>auth.scopes.manage-below</c> (<see cref="ScopeRightFinder"/>); null when nowhere.
    /// </summary>
    private Task<ScopeRef?> FindAssignRightAsync(Guid userId, ScopeChain chain, CancellationToken cancellationToken)
        => _rightFinder.FindAsync(userId, PermissionKeysAuth.RolesAssign, chain, cancellationToken);

    /// <summary>
    /// The caller holds the role's Allow keys at <paramref name="at"/>. If the role's permissions cannot
    /// be read the grant is refused.
    /// </summary>
    private async Task<OperationResult> CheckCallerHoldsRolePermissionsAsync(Guid callerUserId, RoleDto role, ScopeRef at, CancellationToken cancellationToken)
    {
        var grants = await _roleRepository.GetPermissionGrantsAsync(role.Id, cancellationToken);
        if (grants is not { Success: true, Data: not null })
        {
            return OperationResult.Forbidden($"The permissions of the role '{role.Name}' could not be checked.");
        }

        var held = await _holdGuard.CheckHoldsAtAsync(
            callerUserId, grants.Data.Where(g => g.Effect == PermissionEffect.Allow).Select(g => g.PermissionKey), at, cancellationToken);
        return held.Success
            ? held
            : OperationResult.Fail(
                $"You cannot grant the role '{role.Name}' because it has permissions you do not hold.",
                held.StatusCode, held.ErrorCode, held.Errors);
    }

    /// <summary>
    /// GU-103: removing the role lifts the Denies of its policies for that member, so the caller must
    /// hold the denied keys at <paramref name="at"/>. If the role's permissions cannot be read the
    /// removal is refused.
    /// </summary>
    private async Task<OperationResult> CheckCallerCanLiftRoleDeniesAsync(Guid callerUserId, RoleDto role, ScopeRef at, CancellationToken cancellationToken)
    {
        var grants = await _roleRepository.GetPermissionGrantsAsync(role.Id, cancellationToken);
        if (grants is not { Success: true, Data: not null })
        {
            return OperationResult.Forbidden($"The permissions of the role '{role.Name}' could not be checked.");
        }

        var held = await _holdGuard.CheckCanLiftDeniesAtAsync(
            callerUserId, grants.Data.Where(g => g.Effect == PermissionEffect.Deny).Select(g => g.PermissionKey), at, cancellationToken);
        return held.Success
            ? held
            : OperationResult.Fail(
                $"You cannot remove the role '{role.Name}' because it denies permissions you do not hold.",
                held.StatusCode, held.ErrorCode, held.Errors);
    }
}
