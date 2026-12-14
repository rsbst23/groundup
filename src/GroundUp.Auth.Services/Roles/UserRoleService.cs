using GroundUp.Auth.Core;
using GroundUp.Auth.Core.Dtos;
using GroundUp.Auth.Core.Enums;
using GroundUp.Auth.Data.Abstractions;
using GroundUp.Auth.Services.Membership;
using GroundUp.Auth.Services.Scopes;
using GroundUp.Core;
using GroundUp.Core.Abstractions;
using GroundUp.Core.Models;
using GroundUp.Core.Results;
using GroundUp.Core.Scopes;
using GroundUp.Data.Abstractions;
using GroundUp.Events;
using Microsoft.Extensions.Logging;

namespace GroundUp.Auth.Services.Roles;

/// <summary>
/// The single writer of role assignments (GU-68 Requirement 3.1). Implements the public, rule-checked
/// <see cref="IUserRoleService"/> and the internal system path <see cref="IRoleGrantWriter"/>; both
/// share the save, event and cache steps.
/// <para>
/// GU-105: the rule-checked path works at the current scope and needs the person to have an Active
/// membership there (409 <c>NOT_A_MEMBER</c>). The system path (invitations, join links, the default
/// role, provisioning) also accepts a Pending membership: an invitation's role is given when the
/// invitation is sent and counts once it is accepted. GU-116: on the rule-checked path, a person who
/// holds the scope's implicit role but has no Active membership there gets one (created, or an ended
/// one reactivated) in the grant's transaction; otherwise neither path creates or reactivates a membership.
/// </para>
/// </summary>
internal sealed class UserRoleService : IUserRoleService, IRoleGrantWriter
{
    private readonly ICurrentUser _currentUser;
    private readonly ICurrentScope _currentScope;
    private readonly IScopeLevelRegistry _levels;
    private readonly IUserRoleRepository _userRoleRepository;
    private readonly IMembershipRepository _membershipRepository;
    private readonly IRoleRepository _roleRepository;
    private readonly RoleGrantPolicy _policy;
    private readonly LastAdminGuard _lastAdminGuard;
    private readonly ScopeAccessRevoker _accessRevoker;
    private readonly ILogger<UserRoleService> _logger;
    private readonly IUnitOfWork? _unitOfWork;
    private readonly ImplicitAccess? _implicitAccess;
    private readonly IScopeChainService? _chains;

    public UserRoleService(
        ICurrentUser currentUser,
        ICurrentScope currentScope,
        IScopeLevelRegistry levels,
        IUserRoleRepository userRoleRepository,
        IMembershipRepository membershipRepository,
        IRoleRepository roleRepository,
        RoleGrantPolicy policy,
        LastAdminGuard lastAdminGuard,
        ScopeAccessRevoker accessRevoker,
        ILogger<UserRoleService> logger,
        IUnitOfWork? unitOfWork = null,
        ImplicitAccess? implicitAccess = null,
        IScopeChainService? chains = null)
    {
        _unitOfWork = unitOfWork;
        _implicitAccess = implicitAccess;
        _chains = chains;
        _currentUser = currentUser;
        _currentScope = currentScope;
        _levels = levels;
        _userRoleRepository = userRoleRepository;
        _membershipRepository = membershipRepository;
        _roleRepository = roleRepository;
        _policy = policy;
        _lastAdminGuard = lastAdminGuard;
        _accessRevoker = accessRevoker;
        _logger = logger;
    }

    // ── IUserRoleService (rule-checked, current user, current scope) ───────────────

    /// <inheritdoc />
    public Task<OperationResult<UserRoleDto>> AssignRoleAsync(
        Guid userId, Guid roleId, CancellationToken cancellationToken = default)
        => AssignRoleAsync(userId, roleId, at: null, cancellationToken);

    /// <inheritdoc />
    public async Task<OperationResult<UserRoleDto>> AssignRoleAsync(
        Guid userId, Guid roleId, ScopeTargetDto? at, CancellationToken cancellationToken = default)
    {
        var callerId = _currentUser.UserId;
        if (callerId == Guid.Empty)
        {
            return OperationResult<UserRoleDto>.Unauthorized();
        }

        var target = await FindRoleAtAsync(roleId, at, cancellationToken);
        if (!target.Success)
        {
            return Fail<UserRoleDto, (RoleDto, ScopeRef)>(target);
        }

        var (role, scope) = target.Data;
        var check = await _policy.CheckAsync(callerId, userId, role, scope, RoleChange.Assign, RoleAssignmentSource.Manual, cancellationToken);
        if (!check.Success)
        {
            return Fail<UserRoleDto>(check);
        }

        var grant = await GrantInternalAsync(userId, role, scope, RoleAssignmentSource.Manual, allowPending: false, cancellationToken, joinThroughImplicitRole: true);
        if (!grant.Success)
        {
            return Fail<UserRoleDto, RoleGrantResult>(grant);
        }

        await PublishGrantedAsync(grant.Data!, cancellationToken);
        return OperationResult<UserRoleDto>.Ok(grant.Data!.Assignment, statusCode: grant.Data.Created ? 201 : 200);
    }

    /// <inheritdoc />
    public Task<OperationResult> RemoveRoleAsync(
        Guid userId, Guid roleId, CancellationToken cancellationToken = default)
        => RemoveRoleAsync(userId, roleId, at: null, cancellationToken);

    /// <inheritdoc />
    public async Task<OperationResult> RemoveRoleAsync(
        Guid userId, Guid roleId, ScopeTargetDto? at, CancellationToken cancellationToken = default)
    {
        var callerId = _currentUser.UserId;
        if (callerId == Guid.Empty)
        {
            return OperationResult.Unauthorized();
        }

        var target = await FindRoleAtAsync(roleId, at, cancellationToken);
        if (!target.Success)
        {
            return target.AsFailure();
        }

        var (role, scope) = target.Data;
        var check = await _policy.CheckAsync(callerId, userId, role, scope, RoleChange.Remove, RoleAssignmentSource.Manual, cancellationToken);
        if (!check.Success)
        {
            return check;
        }

        var guard = RoleKinds.Classify(role) switch
        {
            RoleKind.SystemAdmin => await _lastAdminGuard.CanRemoveSuperAdminAsync(userId, role.Id, cancellationToken),
            RoleKind.LevelAdmin => await _lastAdminGuard.CanRemoveTenantAdminAsync(userId, scope.ScopeId, cancellationToken),
            _ => OperationResult<bool>.Ok(true)
        };
        if (!guard.Success)
        {
            return guard.AsFailure();
        }

        // An admin removing a role removes it whatever the source. (GU-69: except IdP-group grants.)
        var removed = await _userRoleRepository.RemoveAssignmentsAsync(userId, role.Id, scope.ScopeId, source: null, cancellationToken);
        if (!removed.Success)
        {
            return removed.AsFailure();
        }

        if (removed.Data!.Count == 0)
        {
            return OperationResult.Ok();
        }

        await AfterRemovalAsync(userId, scope.ScopeId, removed.Data, cancellationToken);
        _logger.LogInformation(
            "Role {RoleId} removed from user {UserId} at scope {ScopeId} by {CallerId}",
            role.Id, userId, scope.ScopeId, callerId);
        return OperationResult.Ok();
    }

    /// <inheritdoc />
    public async Task<OperationResult<IReadOnlyList<EntityRefDto>>> ListGrantableRolesAsync(CancellationToken cancellationToken = default)
    {
        var callerId = _currentUser.UserId;
        if (callerId == Guid.Empty)
        {
            return OperationResult<IReadOnlyList<EntityRefDto>>.Unauthorized();
        }

        var chain = await _policy.ResolveTargetAsync(null, _currentScope, cancellationToken);
        if (!chain.Success || chain.Data is null)
        {
            return chain.AsFailure<IReadOnlyList<EntityRefDto>>();
        }

        var scope = chain.Data.Scope;
        var page = await _roleRepository.ListAtAsync(
            chain.Data, new FilterParams { PageSize = PaginationParams.DefaultMaxPageSize, SortBy = "name" }, cancellationToken);
        if (!page.Success || page.Data is null)
        {
            return page.AsFailure<IReadOnlyList<EntityRefDto>>();
        }

        // Each candidate through the same rules as a grant (the permission checks behind them are cached)
        var grantable = new List<EntityRefDto>();
        foreach (var candidate in page.Data.Items.Where(r => r.AssignableLevelKey == scope.LevelKey))
        {
            var role = await _policy.FindVisibleAsync(candidate.Id, chain.Data, cancellationToken);
            if (role is not { Success: true, Data: not null })
            {
                continue;
            }

            var check = await _policy.CheckAsync(
                callerId, Guid.Empty, role.Data, scope.Scope, RoleChange.Assign, RoleAssignmentSource.Manual, cancellationToken);
            if (check.Success)
            {
                grantable.Add(new EntityRefDto(candidate.Id, candidate.Name));
            }
        }

        return OperationResult<IReadOnlyList<EntityRefDto>>.Ok(grantable);
    }

    /// <inheritdoc />
    public async Task<OperationResult<bool>> CanGrantRoleAsync(Guid roleId, CancellationToken cancellationToken = default)
    {
        ScopeTargetDto? at = null;
        var callerId = _currentUser.UserId;
        if (callerId == Guid.Empty)
        {
            return OperationResult<bool>.Unauthorized();
        }

        var target = await FindRoleAtAsync(roleId, at, cancellationToken);
        if (!target.Success)
        {
            return Fail<bool, (RoleDto, ScopeRef)>(target);
        }

        var (role, scope) = target.Data;
        var check = await _policy.CheckAsync(callerId, Guid.Empty, role, scope, RoleChange.Assign, RoleAssignmentSource.Manual, cancellationToken);
        return OperationResult<bool>.Ok(check.Success);
    }

    // ── IRoleGrantWriter (system path) ──────────────────────────────────────────────

    /// <inheritdoc />
    public async Task<OperationResult<RoleGrantResult>> GrantAsync(
        Guid userId,
        Guid roleId,
        Guid tenantId,
        RoleAssignmentSource source,
        bool deferEvents = false,
        CancellationToken cancellationToken = default)
    {
        // G1: a role of the tenant, of a tenant above it or of System, assignable at the Tenant level
        var roleResult = await _policy.FindAssignableInTenantAsync(roleId, tenantId, cancellationToken);
        if (!roleResult.Success || roleResult.Data is null)
        {
            return roleResult.AsFailure<RoleGrantResult>();
        }

        if (await AuthScopeRefs.ForTenantAsync(_levels, tenantId, cancellationToken) is not { } scope)
        {
            return OperationResult<RoleGrantResult>.NotFound("Scope not found.");
        }

        var grant = await GrantInternalAsync(userId, roleResult.Data, scope, source, allowPending: true, cancellationToken);
        if (grant.Success && !deferEvents)
        {
            await PublishGrantedAsync(grant.Data!, cancellationToken);
        }

        return grant;
    }

    /// <inheritdoc />
    public async Task<OperationResult<RoleGrantResult>> GrantAtAsync(
        Guid userId,
        RoleDto role,
        ScopeRef scope,
        RoleAssignmentSource source,
        bool deferEvents = false,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(role);
        var grant = await GrantInternalAsync(userId, role, scope, source, allowPending: true, cancellationToken);
        if (grant.Success && !deferEvents)
        {
            await PublishGrantedAsync(grant.Data!, cancellationToken);
        }

        return grant;
    }

    /// <inheritdoc />
    public async Task PublishGrantedAsync(RoleGrantResult grant, CancellationToken cancellationToken = default)
    {
        if (!grant.Created)
        {
            return;
        }

        var assignment = grant.Assignment;
        _accessRevoker.EvictPermissions(assignment.UserId, assignment.TenantId);
        await _accessRevoker.PublishSafelyAsync(new EntityCreatedEvent<UserRoleDto>
        {
            Entity = assignment,
            TenantId = assignment.TenantId,
            UserId = assignment.UserId
        }, cancellationToken);
    }

    /// <inheritdoc />
    public async Task<OperationResult> RemoveBySourceAsync(
        Guid userId,
        Guid tenantId,
        RoleAssignmentSource source,
        CancellationToken cancellationToken = default)
    {
        var removed = await _userRoleRepository.RemoveAssignmentsAsync(userId, roleId: null, tenantId, source, cancellationToken);
        if (!removed.Success)
        {
            return removed.AsFailure();
        }

        if (removed.Data!.Count > 0)
        {
            await AfterRemovalAsync(userId, tenantId, removed.Data, cancellationToken);
        }

        return OperationResult.Ok();
    }

    // ── Shared steps ────────────────────────────────────────────────────────────────

    /// <summary>
    /// The role for a rule-checked call, at the current scope (the session's scope, else its tenant,
    /// else System). Whether the role may be assigned there is the grant policy's question.
    /// </summary>
    private async Task<OperationResult<(RoleDto Role, ScopeRef Scope)>> FindRoleAtAsync(
        Guid roleId, ScopeTargetDto? at, CancellationToken cancellationToken)
    {
        var chain = await _policy.ResolveTargetAsync(at, _currentScope, cancellationToken);
        if (!chain.Success || chain.Data is null)
        {
            return OperationResult<(RoleDto, ScopeRef)>.Fail(chain.Message, chain.StatusCode, chain.ErrorCode);
        }

        var roleResult = await _policy.FindVisibleAsync(roleId, chain.Data, cancellationToken);
        return roleResult is { Success: true, Data: not null }
            ? OperationResult<(RoleDto, ScopeRef)>.Ok((roleResult.Data, chain.Data.Scope.Scope))
            : OperationResult<(RoleDto, ScopeRef)>.NotFound("Role not found.");
    }

    /// <summary>
    /// Saves the assignment after checking the membership at the scope (Active, or also Pending on the
    /// system path; otherwise 409 <c>NOT_A_MEMBER</c>). No rules, no events.
    /// </summary>
    private async Task<OperationResult<RoleGrantResult>> GrantInternalAsync(
        Guid userId, RoleDto role, ScopeRef scope, RoleAssignmentSource source, bool allowPending, CancellationToken cancellationToken,
        bool joinThroughImplicitRole = false)
    {
        if (_unitOfWork is null)
        {
            return await GrantCheckedAsync(userId, role, scope, source, allowPending, lockMembership: false, joinThroughImplicitRole, cancellationToken);
        }

        // G11: the membership row is locked while it is checked and the assignment inserted, so a
        // cascade ending the membership cannot slip in between and leave the assignment behind
        OperationResult<RoleGrantResult>? granted = null;
        var transaction = await _unitOfWork.ExecuteInTransactionAsync(
            async ct => granted = await GrantCheckedAsync(userId, role, scope, source, allowPending, lockMembership: true, joinThroughImplicitRole, ct),
            cancellationToken);
        return transaction.Success && granted is not null
            ? granted
            : transaction.AsFailure<RoleGrantResult>();
    }

    private async Task<OperationResult<RoleGrantResult>> GrantCheckedAsync(
        Guid userId, RoleDto role, ScopeRef scope, RoleAssignmentSource source, bool allowPending, bool lockMembership,
        bool joinThroughImplicitRole, CancellationToken cancellationToken)
    {
        var membership = await _membershipRepository.GetAsync(userId, scope, cancellationToken);
        if (lockMembership && membership is { Success: true, Data: not null })
        {
            await _membershipRepository.LockAsync([membership.Data.Id], cancellationToken);
            membership = await _membershipRepository.GetAsync(userId, scope, cancellationToken);
        }

        var isMember = membership is { Success: true, Data: not null }
            && (membership.Data.Status == MembershipStatus.Active
                || (allowPending && membership.Data.Status == MembershipStatus.Pending));
        if (!isMember && joinThroughImplicitRole && membership is not { Success: true, Data.Status: MembershipStatus.Pending })
        {
            isMember = await JoinThroughImplicitRoleAsync(userId, scope, membership is { Success: true, Data: { } ended } ? ended : null, cancellationToken);
        }

        if (!isMember)
        {
            return OperationResult<RoleGrantResult>.Fail(
                "The person must be an active member here before they can be given a role.", 409, AuthErrorCodes.NotAMember);
        }

        var existing = await FindAssignmentAsync(userId, role.Id, scope, source, cancellationToken);
        if (existing is not null)
        {
            return OperationResult<RoleGrantResult>.Ok(new RoleGrantResult(existing, Created: false));
        }

        var added = await _userRoleRepository.AddAtAsync(
            new UserRoleDto(Guid.Empty, userId, role.Id, scope.ScopeId, role.Name, source), scope, cancellationToken);
        if (added.Success && added.Data is not null)
        {
            return OperationResult<RoleGrantResult>.Ok(new RoleGrantResult(added.Data, Created: true));
        }

        // A concurrent grant of the same role and source won the insert: report it as already there
        existing = await FindAssignmentAsync(userId, role.Id, scope, source, cancellationToken);
        return existing is not null
            ? OperationResult<RoleGrantResult>.Ok(new RoleGrantResult(existing, Created: false))
            : added.AsFailure<RoleGrantResult>();
    }

    /// <summary>
    /// GU-116 design §5: when the person holds the scope's implicit role, gives them an Active membership
    /// there under their nearest Active membership above (locked, as a member add does): the ended one
    /// is reactivated, else a new one is added. Runs in the grant's transaction.
    /// </summary>
    /// <returns>Whether they are now an Active member.</returns>
    private async Task<bool> JoinThroughImplicitRoleAsync(Guid userId, ScopeRef scope, MembershipDto? ended, CancellationToken cancellationToken)
    {
        if (_implicitAccess is null || _chains is null
            || await _chains.GetChainAsync(scope, cancellationToken) is not { } chain
            || !await _implicitAccess.HoldsAsync(userId, chain, cancellationToken))
        {
            return false;
        }

        MembershipDto? parent = null;
        foreach (var node in chain.Nodes.Skip(1))
        {
            var above = await _membershipRepository.GetAsync(userId, node.Scope, cancellationToken);
            if (above is { Success: true, Data.IsActive: true })
            {
                parent = above.Data;
                break;
            }
        }

        if (parent is null)
        {
            return false;
        }

        await _membershipRepository.LockAsync([parent.Id], cancellationToken);
        if (ended is not null)
        {
            if (ended.ParentMembershipId != parent.Id
                && !(await _membershipRepository.SetParentAsync(ended.Id, parent.Id, cancellationToken)).Success)
            {
                return false;
            }

            return (await _membershipRepository.SetStatusAsync(ended.Id, MembershipStatus.Active, cancellationToken)).Success;
        }

        var added = await _membershipRepository.AddAsync(
            new MembershipDto(Guid.Empty, userId, scope.LevelId, scope.ScopeId, parent.Id, null, MembershipStatus.Active), cancellationToken);
        if (added.Success)
        {
            _logger.LogInformation(
                "User {UserId} became a member of scope {ScopeId} through its implicit role", userId, scope.ScopeId);
        }

        return added.Success;
    }

    private async Task<UserRoleDto?> FindAssignmentAsync(
        Guid userId, Guid roleId, ScopeRef scope, RoleAssignmentSource source, CancellationToken cancellationToken)
    {
        var rows = await _userRoleRepository.GetAssignmentsAsync(userId, roleId, scope.ScopeId, cancellationToken);
        return rows.Success ? rows.Data?.FirstOrDefault(r => r.Source == source) : null;
    }

    /// <summary>
    /// After roles were removed: one role-removed event per row, then revocation and cache eviction,
    /// because the user's tokens carry the old roles.
    /// </summary>
    private Task AfterRemovalAsync(
        Guid userId, Guid tenantId, IReadOnlyList<UserRoleDto> removed, CancellationToken cancellationToken)
        => _accessRevoker.EndAccessAsync(userId, tenantId, removed, cancellationToken);
    private static OperationResult<T> Fail<T>(OperationResult source)
        => source.AsFailure<T>();

    private static OperationResult<T> Fail<T, TSource>(OperationResult<TSource> source)
        => source.AsFailure<T>();
}
