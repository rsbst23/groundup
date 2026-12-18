using GroundUp.Auth.Core;
using GroundUp.Auth.Core.Permissions;
using GroundUp.Auth.Core.Dtos;
using GroundUp.Auth.Core.Enums;
using GroundUp.Auth.Data.Abstractions;
using GroundUp.Auth.Services.Events;
using GroundUp.Auth.Services.Roles;
using GroundUp.Core.Abstractions;
using GroundUp.Core.Models;
using GroundUp.Core.Results;
using GroundUp.Core.Scopes;
using GroundUp.Data.Abstractions;
using Microsoft.Extensions.Logging;

namespace GroundUp.Auth.Services.Membership;

/// <summary>
/// Default <see cref="IMemberManagementService"/>, at the current scope (GU-105 design §5.4). Reads are
/// checked by the authorization proxy; adding and removing are checked here, because the right may be
/// held above the scope (<see cref="ScopeRightFinder"/>). Removing also checks the per-role rules and
/// the last-admin guard, and ends the memberships below.
/// </summary>
internal sealed class MemberManagementService : IMemberManagementService
{
    private readonly ICurrentUser _currentUser;
    private readonly ICurrentScope _currentScope;
    private readonly IScopeChainService _chains;
    private readonly IScopeLevelRegistry _levels;
    private readonly IUserTenantRepository _userTenantRepository;
    private readonly IMembershipRepository _membershipRepository;
    private readonly IUserRoleRepository _userRoleRepository;
    private readonly IRoleRepository _roleRepository;
    private readonly IUserRepository _userRepository;
    private readonly IInvitationRepository _invitationRepository;
    private readonly RoleGrantPolicy _rolePolicy;
    private readonly LastAdminGuard _lastAdminGuard;
    private readonly MembershipCascade _cascade;
    private readonly ScopeAccessRevoker _accessRevoker;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IPermissionService _permissionService;
    private readonly ScopeRightFinder _rightFinder;
    private readonly ILogger<MemberManagementService> _logger;
    private readonly IPermissionRepository? _permissionRepository;
    private readonly PermissionCatalog? _catalog;
    private readonly IUserRoleService? _userRoleService;
    private readonly GroundUp.Auth.Services.Scopes.ImplicitAccess? _implicitAccess;

    /// <summary>
    /// Initializes a new instance of <see cref="MemberManagementService"/>. The permission repository
    /// is used by the explanation (GU-103) only, the user role service by the bulk add's role (task 13);
    /// both registered by <c>AddGroundUpAuth</c>.
    /// </summary>
    public MemberManagementService(
        ICurrentUser currentUser,
        ICurrentScope currentScope,
        IScopeChainService chains,
        IScopeLevelRegistry levels,
        IUserTenantRepository userTenantRepository,
        IMembershipRepository membershipRepository,
        IUserRoleRepository userRoleRepository,
        IRoleRepository roleRepository,
        IUserRepository userRepository,
        IInvitationRepository invitationRepository,
        RoleGrantPolicy rolePolicy,
        LastAdminGuard lastAdminGuard,
        MembershipCascade cascade,
        ScopeAccessRevoker accessRevoker,
        IUnitOfWork unitOfWork,
        IPermissionService permissionService,
        ILogger<MemberManagementService> logger,
        IPermissionRepository? permissionRepository = null,
        IUserRoleService? userRoleService = null,
        GroundUp.Auth.Services.Scopes.ImplicitAccess? implicitAccess = null,
        PermissionCatalog? catalog = null)
    {
        _currentUser = currentUser;
        _currentScope = currentScope;
        _chains = chains;
        _levels = levels;
        _userTenantRepository = userTenantRepository;
        _membershipRepository = membershipRepository;
        _userRoleRepository = userRoleRepository;
        _roleRepository = roleRepository;
        _userRepository = userRepository;
        _invitationRepository = invitationRepository;
        _rolePolicy = rolePolicy;
        _lastAdminGuard = lastAdminGuard;
        _cascade = cascade;
        _accessRevoker = accessRevoker;
        _unitOfWork = unitOfWork;
        _permissionService = permissionService;
        _rightFinder = new ScopeRightFinder(permissionService);
        _logger = logger;
        _permissionRepository = permissionRepository;
        _userRoleService = userRoleService;
        _implicitAccess = implicitAccess;
        _catalog = catalog;
    }

    /// <inheritdoc />
    public async Task<OperationResult<PaginatedData<TenantMemberDto>>> ListMembersAsync(
        FilterParams filterParams,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(filterParams);
        var chain = await CurrentChainAsync(cancellationToken);
        return chain is null
            ? ScopeNotFound<PaginatedData<TenantMemberDto>>()
            : await _userTenantRepository.GetMembersAsync(chain.Scope.Scope.ScopeId, filterParams, cancellationToken);
    }

    /// <inheritdoc />
    public async Task<OperationResult<PaginatedData<TenantMemberDto>>> ListRoleMembersAsync(
        Guid roleId,
        FilterParams filterParams,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(filterParams);
        var chain = await CurrentChainAsync(cancellationToken);
        if (chain is null)
        {
            return ScopeNotFound<PaginatedData<TenantMemberDto>>();
        }

        // G9: the role must be visible here (owned at the scope or above)
        var role = await _roleRepository.GetAtAsync(roleId, chain, cancellationToken);
        if (!role.Success || role.Data is null)
        {
            return OperationResult<PaginatedData<TenantMemberDto>>.NotFound("Role not found.");
        }

        return await _userTenantRepository.GetRoleMembersAsync(chain.Scope.Scope.ScopeId, roleId, filterParams, cancellationToken);
    }

    /// <inheritdoc />
    public async Task<OperationResult<TenantMemberDto>> GetMemberAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var chain = await CurrentChainAsync(cancellationToken);
        return chain is null
            ? ScopeNotFound<TenantMemberDto>()
            : await _userTenantRepository.GetMemberAsync(chain.Scope.Scope.ScopeId, userId, cancellationToken);
    }

    /// <inheritdoc />
    public async Task<OperationResult<MembershipDto>> AddMemberAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var here = await CheckAddHereAsync(cancellationToken);
        return here.Success && here.Data is { } target
            ? await AddCheckedAsync(userId, target, cancellationToken)
            : here.AsFailure<MembershipDto>();
    }

    /// <inheritdoc />
    public async Task<OperationResult<IReadOnlyList<AddMemberOutcomeDto>>> AddMembersAsync(
        AddMembersDto request, CancellationToken cancellationToken = default)
    {
        const int maxPeople = 100;
        var userIds = (request?.UserIds ?? []).Where(id => id != Guid.Empty).Distinct().ToList();
        if (userIds.Count == 0)
        {
            return OperationResult<IReadOnlyList<AddMemberOutcomeDto>>.BadRequest("Pick at least one person to add.");
        }

        if (userIds.Count > maxPeople)
        {
            return OperationResult<IReadOnlyList<AddMemberOutcomeDto>>.BadRequest($"Add at most {maxPeople} people at a time.");
        }

        var here = await CheckAddHereAsync(cancellationToken);
        if (!here.Success || here.Data is not { } target)
        {
            return here.AsFailure<IReadOnlyList<AddMemberOutcomeDto>>();
        }

        // The role is checked once for the caller, before anyone is added
        var roleId = request!.RoleId;
        if (roleId is { } role)
        {
            if (_userRoleService is null)
            {
                return OperationResult<IReadOnlyList<AddMemberOutcomeDto>>.BadRequest("Roles cannot be given while adding members here.");
            }

            var canGrant = await _userRoleService.CanGrantRoleAsync(role, cancellationToken);
            if (!canGrant.Success)
            {
                return canGrant.AsFailure<IReadOnlyList<AddMemberOutcomeDto>>();
            }

            if (!canGrant.Data)
            {
                return OperationResult<IReadOnlyList<AddMemberOutcomeDto>>.Forbidden("You cannot give this role here.");
            }
        }

        // Each person on their own: those who can be added are, the others are reported
        var outcomes = new List<AddMemberOutcomeDto>();
        foreach (var userId in userIds)
        {
            var added = await AddCheckedAsync(userId, target, cancellationToken);
            if (!added.Success)
            {
                outcomes.Add(new AddMemberOutcomeDto(userId, false, null, added.ErrorCode, added.Message));
                continue;
            }

            if (roleId is not { } given)
            {
                outcomes.Add(new AddMemberOutcomeDto(userId, true, null, null, null));
                continue;
            }

            var granted = await _userRoleService!.AssignRoleAsync(userId, given, cancellationToken);
            outcomes.Add(granted.Success
                ? new AddMemberOutcomeDto(userId, true, true, null, null)
                : new AddMemberOutcomeDto(userId, true, false, granted.ErrorCode, granted.Message));
        }

        return OperationResult<IReadOnlyList<AddMemberOutcomeDto>>.Ok(outcomes);
    }

    /// <inheritdoc />
    public async Task<OperationResult<PaginatedData<AddableMemberDto>>> ListAddableMembersAsync(
        FilterParams filterParams, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(filterParams);
        var here = await CheckAddHereAsync(cancellationToken);
        if (!here.Success || here.Data is not { } target)
        {
            return here.AsFailure<PaginatedData<AddableMemberDto>>();
        }

        var above = target.Rule == MembershipRule.Parent
            ? [target.Chain.Nodes[1]]
            : target.Chain.Nodes.Skip(1).ToList();
        var page = await _membershipRepository.ListCandidatesAsync(
            above.Select(n => n.Scope).ToList(), target.Chain.Scope.Scope, filterParams, cancellationToken);
        if (!page.Success || page.Data is null)
        {
            return page.AsFailure<PaginatedData<AddableMemberDto>>();
        }

        return OperationResult<PaginatedData<AddableMemberDto>>.Ok(new PaginatedData<AddableMemberDto>
        {
            // The nearest scope above where they are a member: the chain is most specific first
            Items = page.Data.Items
                .Select(c => (Candidate: c, Node: above.First(n => c.MemberOfScopeIds.Contains(n.Scope.ScopeId))))
                .Select(x => new AddableMemberDto(
                    x.Candidate.UserId, x.Candidate.Email, x.Candidate.DisplayName, x.Node.LevelKey, x.Node.Scope.ScopeId, x.Node.Name))
                .ToList(),
            PageNumber = page.Data.PageNumber,
            PageSize = page.Data.PageSize,
            TotalRecords = page.Data.TotalRecords
        });
    }
    /// <inheritdoc />
    public async Task<OperationResult<MembershipDto>> AddSystemMemberAsync(string email, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(email))
        {
            return OperationResult<MembershipDto>.BadRequest("An email address is required.");
        }

        // System members are people of the shared realm (GU-69)
        var user = await _userRepository.GetByEmailAsync(email.Trim(), realmName: null, cancellationToken);
        if (!user.Success || user.Data is null)
        {
            return OperationResult<MembershipDto>.NotFound("No user with this email address has signed in yet.");
        }

        var systemLevel = await _levels.GetAsync(ScopeLevelKeys.System, cancellationToken);
        if (systemLevel is null)
        {
            return ScopeNotFound<MembershipDto>();
        }

        return await AddOrReactivateAsync(user.Data.Id, new ScopeRef(systemLevel.Id, ScopeIds.System), parent: null, cancellationToken);
    }

    /// <inheritdoc />
    public async Task<OperationResult<MemberRemovalDto>> RemoveMemberAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var chain = await CurrentChainAsync(cancellationToken);
        if (chain is null)
        {
            return OperationResult<MemberRemovalDto>.NotFound("Scope not found.");
        }

        if (await _rightFinder.FindAsync(_currentUser.UserId, PermissionKeysAuth.MembersDelete, chain, cancellationToken) is null)
        {
            return OperationResult<MemberRemovalDto>.Forbidden("You do not have permission to remove members here.");
        }

        var removed = await RemoveAtAsync(userId, chain, cancellationToken);
        if (!removed.Success)
        {
            return removed.AsFailure<MemberRemovalDto>();
        }

        // GU-116: removal ends the explicit membership; the implicit role stays while they qualify above
        var keeps = _implicitAccess is not null && await _implicitAccess.HoldsAsync(userId, chain, cancellationToken);
        return OperationResult<MemberRemovalDto>.Ok(new MemberRemovalDto(keeps));
    }

    /// <inheritdoc />
    public async Task<OperationResult<PaginatedData<TenantMemberDto>>> ListSystemMembersAsync(
        FilterParams filterParams,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(filterParams);
        return await _userTenantRepository.GetMembersAsync(ScopeIds.System, filterParams, cancellationToken);
    }

    /// <inheritdoc />
    public async Task<OperationResult> RemoveSystemMemberAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var systemLevel = await _levels.GetAsync(ScopeLevelKeys.System, cancellationToken);
        var chain = systemLevel is null ? null : await _chains.GetChainAsync(new ScopeRef(systemLevel.Id, ScopeIds.System), cancellationToken);
        return chain is null
            ? OperationResult.NotFound("Scope not found.")
            : await RemoveAtAsync(userId, chain, cancellationToken);
    }

    /// <summary>
    /// Removes the member at the chain's scope once the caller's right to manage members was checked:
    /// the per-role rules, the last-admin guard, then the cascade.
    /// </summary>
    private async Task<OperationResult> RemoveAtAsync(Guid userId, ScopeChain chain, CancellationToken cancellationToken)
    {
        var scope = chain.Scope.Scope;
        var membership = await _membershipRepository.GetAsync(userId, scope, cancellationToken);
        if (membership is not { Success: true, Data.Status: MembershipStatus.Active or MembershipStatus.Pending })
        {
            return OperationResult.NotFound("The user is not a member here.");
        }

        // Removing a member removes their roles, so the caller must be allowed to remove each of them.
        // Without this a holder of auth.members.delete could remove an Admin.
        var rolesCheck = await CheckCanRemoveRolesAsync(userId, scope, cancellationToken);
        if (!rolesCheck.Success)
        {
            return rolesCheck;
        }

        var guard = await _lastAdminGuard.CanLeaveScopeAsync(userId, chain, cancellationToken);
        if (!guard.Success)
        {
            return guard.AsFailure();
        }

        // A pending member's invitation goes first, so its link can never re-activate the membership
        if (membership.Data.Status == MembershipStatus.Pending && chain.Scope.LevelKey == ScopeLevelKeys.Tenant)
        {
            var revoked = await RevokeInvitationsAsync(userId, scope.ScopeId, cancellationToken);
            if (!revoked.Success)
            {
                return revoked;
            }
        }

        var ended = await _cascade.EndAsync(membership.Data, cancellationToken);
        if (!ended.Success)
        {
            return ended;
        }

        _logger.LogInformation(
            "Member {UserId} removed from scope {ScopeId} by {CallerId}", userId, scope.ScopeId, _currentUser.UserId);
        return OperationResult.Ok();
    }

    /// <inheritdoc />
    public async Task<OperationResult<PaginatedData<EffectivePermissionDto>>> GetEffectivePermissionsAsync(
        Guid userId,
        FilterParams filterParams,
        Guid? tenantId = null,
        CancellationToken cancellationToken = default)
        => await GetEffectivePermissionsAsync(
            userId, filterParams, tenantId is { } id ? new ScopeTargetDto(ScopeLevelKeys.Tenant, id) : null, cancellationToken);

    /// <inheritdoc />
    public async Task<OperationResult<PaginatedData<EffectivePermissionDto>>> GetEffectivePermissionsAsync(
        Guid userId,
        FilterParams filterParams,
        ScopeTargetDto? at,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(filterParams);
        if (_permissionRepository is null)
        {
            throw new InvalidOperationException("The permission explanation needs the services registered by AddGroundUpAuth.");
        }

        var chain = await CurrentChainAsync(cancellationToken);
        if (chain is null)
        {
            return ScopeNotFound<PaginatedData<EffectivePermissionDto>>();
        }

        var currentScopeId = chain.Scope.Scope.ScopeId;
        var member = await _userTenantRepository.GetMemberAsync(currentScopeId, userId, cancellationToken);
        if (!member.Success)
        {
            return member.AsFailure<PaginatedData<EffectivePermissionDto>>();
        }

        // The target is the current scope, or a scope at or below it (agreed with Rob in task 10)
        var target = await ScopeTargets.ResolveAsync(at, _currentScope, _chains, _levels, cancellationToken);
        if (!target.Success || target.Data is null)
        {
            return OperationResult<PaginatedData<EffectivePermissionDto>>.NotFound("Scope not found.");
        }

        var report = await _permissionService.GetEffectivePermissionsAsync(userId, target.Data.Scope.Scope, cancellationToken);
        if (report.Chain is null)
        {
            return OperationResult<PaginatedData<EffectivePermissionDto>>.NotFound("Scope not found.");
        }

        var catalogue = await _permissionRepository.ListAllAsync(cancellationToken);
        if (!catalogue.Success || catalogue.Data is null)
        {
            return catalogue.AsFailure<PaginatedData<EffectivePermissionDto>>();
        }

        var scopeNames = report.Chain.Nodes.ToDictionary(n => n.Scope.ScopeId, n => n.Name);
        var rows = EffectivePermissionRows.Build(
            report,
            catalogue.Data.Where(p => !(_catalog?.IsSystemOnly(p.Key) ?? false)),
            scopeNames);
        return OperationResult<PaginatedData<EffectivePermissionDto>>.Ok(EffectivePermissionRows.Page(rows, filterParams));
    }

    // ── Helpers ───────────────────────────────────────────────────

    private async Task<ScopeChain?> CurrentChainAsync(CancellationToken cancellationToken)
        => await _currentScope.GetAsync(cancellationToken) is { } scope
            ? await _chains.GetChainAsync(scope, cancellationToken)
            : null;

    /// <summary>
    /// Adds the membership at <paramref name="scope"/>, under <paramref name="parent"/> (null at
    /// System), or reactivates an Inactive one. With the parent row locked, so a cascade from the
    /// parent cannot end it in between (G11). An Active or Pending membership is returned as is.
    /// </summary>
    private async Task<OperationResult<MembershipDto>> AddOrReactivateAsync(
        Guid userId, ScopeRef scope, MembershipDto? parent, CancellationToken cancellationToken)
    {
        OperationResult<MembershipDto>? outcome = null;
        var changed = false;
        var transaction = await _unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            if (parent is not null)
            {
                await _membershipRepository.LockAsync([parent.Id], ct);
                var stillActive = await _membershipRepository.GetAsync(userId, new ScopeRef(parent.LevelId, parent.ScopeId), ct);
                if (stillActive is not { Success: true, Data.Status: MembershipStatus.Active })
                {
                    outcome = NotAMember<MembershipDto>("the scope above");
                    return;
                }
            }

            var existing = await _membershipRepository.GetAsync(userId, scope, ct);
            if (existing is { Success: true, Data: not null })
            {
                if (existing.Data.Status != MembershipStatus.Inactive)
                {
                    outcome = OperationResult<MembershipDto>.Ok(existing.Data);
                    return;
                }

                // G7: children of an earlier membership stay Inactive; only this one comes back, under
                // the parent found now (it may differ from the earlier one under AnyAncestor)
                if (existing.Data.ParentMembershipId != parent?.Id)
                {
                    var moved = await _membershipRepository.SetParentAsync(existing.Data.Id, parent?.Id, ct);
                    if (!moved.Success)
                    {
                        outcome = moved.AsFailure<MembershipDto>();
                        return;
                    }
                }
                var reactivated = await _membershipRepository.SetStatusAsync(existing.Data.Id, MembershipStatus.Active, ct);
                changed = reactivated.Success;
                outcome = reactivated.Success
                    ? OperationResult<MembershipDto>.Ok(existing.Data with { Status = MembershipStatus.Active, ParentMembershipId = parent?.Id })
                    : reactivated.AsFailure<MembershipDto>();
                return;
            }

            outcome = await _membershipRepository.AddAsync(
                new MembershipDto(Guid.Empty, userId, scope.LevelId, scope.ScopeId, parent?.Id, null, MembershipStatus.Active), ct);
            changed = outcome.Success;
        }, cancellationToken);

        if (!transaction.Success)
        {
            return transaction.AsFailure<MembershipDto>();
        }

        if (changed)
        {
            // The new membership can make assignments count; the next check reads the database
            _accessRevoker.EvictPermissions(userId, scope.ScopeId);
            _logger.LogInformation(
                "User {UserId} added to scope {ScopeId} by {CallerId}", userId, scope.ScopeId, _currentUser.UserId);
        }

        return outcome ?? OperationResult<MembershipDto>.Fail("The membership could not be added.", 500);
    }

    private async Task<OperationResult> RevokeInvitationsAsync(Guid userId, Guid tenantId, CancellationToken cancellationToken)
    {
        var revoked = await _invitationRepository.RevokePendingForUserAsync(tenantId, userId, _currentUser.UserId, cancellationToken);
        if (!revoked.Success || revoked.Data is null)
        {
            return revoked.AsFailure();
        }

        foreach (var invitationId in revoked.Data)
        {
            await _accessRevoker.PublishSafelyAsync(
                new InvitationRevoked { InvitationId = invitationId, InvitedUserId = userId, TenantId = tenantId, UserId = _currentUser.UserId },
                cancellationToken);
        }

        return OperationResult.Ok();
    }

    /// <summary>The caller may remove every role the member holds at the scope (the grant policy's rules).</summary>
    private async Task<OperationResult> CheckCanRemoveRolesAsync(Guid userId, ScopeRef scope, CancellationToken cancellationToken)
    {
        var assignments = await _userRoleRepository.GetAllForTenantAsync(userId, scope.ScopeId, cancellationToken);
        if (!assignments.Success || assignments.Data is null)
        {
            return assignments.AsFailure();
        }

        foreach (var assignment in assignments.Data.DistinctBy(a => a.RoleId))
        {
            // The policy reads the role at the scope's chain by id; the name is for its messages
            var role = new RoleDto(assignment.RoleId, assignment.RoleName, null, RoleType.Application, scope.ScopeId, false);
            var check = await _rolePolicy.CheckAsync(
                _currentUser.UserId, userId, role, scope, RoleChange.Remove, RoleAssignmentSource.Manual, cancellationToken);
            if (!check.Success && check.ErrorCode == AuthErrorCodes.PermissionNotHeld)
            {
                // GU-103: the role denies keys the caller does not hold; removing the member would lift them
                return OperationResult.Fail(
                    $"You cannot remove this member because their role '{assignment.RoleName}' denies permissions you do not hold.",
                    check.StatusCode, check.ErrorCode, check.Errors);
            }

            if (!check.Success && check.StatusCode != 404)
            {
                return OperationResult.Forbidden(
                    $"You cannot remove this member because you are not allowed to remove their role '{assignment.RoleName}'.");
            }
        }

        return OperationResult.Ok();
    }

    /// <summary>The current scope's chain and its level's membership rule, once adding there is allowed.</summary>
    private sealed record AddTarget(ScopeChain Chain, MembershipRule Rule);

    /// <summary>
    /// Whether the caller may add members at the current scope at all: not at System nor directly under
    /// it (D2), with <c>auth.members.create</c> (<see cref="ScopeRightFinder"/>), and not at a level with
    /// rule <see cref="MembershipRule.None"/> (task 13).
    /// </summary>
    private async Task<OperationResult<AddTarget>> CheckAddHereAsync(CancellationToken cancellationToken)
    {
        var chain = await CurrentChainAsync(cancellationToken);
        if (chain is null)
        {
            return ScopeNotFound<AddTarget>();
        }

        // D2: nobody is added to System here, nor straight into a top-level scope without consent
        if (chain.Scope.LevelKey == ScopeLevelKeys.System)
        {
            return OperationResult<AddTarget>.BadRequest("System members are added by email by a System Admin.");
        }

        if (chain.Nodes.Count < 2 || chain.Nodes[1].LevelKey == ScopeLevelKeys.System)
        {
            return OperationResult<AddTarget>.BadRequest(
                "People join an organization through an invitation or a join link, not by being added directly.");
        }

        if (await _rightFinder.FindAsync(_currentUser.UserId, PermissionKeysAuth.MembersCreate, chain, cancellationToken) is null)
        {
            return OperationResult<AddTarget>.Forbidden("You do not have permission to add members here.");
        }

        // The level's membership rule (task 13): who may be added, and under which membership above
        var level = await _levels.GetAsync(chain.Scope.Scope.LevelId, cancellationToken);
        var rule = level?.MembershipRule ?? MembershipRule.AnyAncestor;
        if (rule == MembershipRule.None)
        {
            return OperationResult<AddTarget>.Fail(
                $"People join {chain.Scope.Name} by invitation, not by being added directly.", 400, AuthErrorCodes.InvitationRequired);
        }

        return OperationResult<AddTarget>.Ok(new AddTarget(chain, rule));
    }

    /// <summary>Adds one person at an allowed target: they must meet the rule (409 <c>NOT_A_MEMBER</c>).</summary>
    private async Task<OperationResult<MembershipDto>> AddCheckedAsync(Guid userId, AddTarget target, CancellationToken cancellationToken)
    {
        var parent = await FindParentMembershipAsync(userId, target.Chain, target.Rule, cancellationToken);
        if (parent is null)
        {
            return NotAMember<MembershipDto>(RequiredScopesText(target.Chain, target.Rule));
        }

        return await AddOrReactivateAsync(userId, target.Chain.Scope.Scope, parent, cancellationToken);
    }
    /// <summary>
    /// The membership a new membership at the chain's scope hangs under: the user's Active membership
    /// at the parent scope (<see cref="MembershipRule.Parent"/>), or at the nearest scope above that
    /// has one (<see cref="MembershipRule.AnyAncestor"/>, up to System). Null when there is none.
    /// </summary>
    private async Task<MembershipDto?> FindParentMembershipAsync(
        Guid userId, ScopeChain chain, MembershipRule rule, CancellationToken cancellationToken)
    {
        if (rule == MembershipRule.Parent)
        {
            var parent = await _membershipRepository.GetAsync(userId, chain.Nodes[1].Scope, cancellationToken);
            return parent is { Success: true, Data.Status: MembershipStatus.Active } ? parent.Data : null;
        }
        var all = await _membershipRepository.GetForUserAsync(userId, cancellationToken: cancellationToken);
        if (all is not { Success: true, Data: not null })
        {
            return null;
        }
        return chain.Nodes.Skip(1)
            .Select(node => all.Data.FirstOrDefault(m =>
                m.LevelId == node.Scope.LevelId && m.ScopeId == node.Scope.ScopeId && m.Status == MembershipStatus.Active))
            .FirstOrDefault(m => m is not null);
    }

    /// <summary>The scopes named in a NOT_A_MEMBER message: "Acme West", or "Acme West, Acme or System".</summary>
    private static string RequiredScopesText(ScopeChain chain, MembershipRule rule)
    {
        if (rule == MembershipRule.Parent)
        {
            return chain.Nodes[1].Name;
        }
        var names = chain.Nodes.Skip(1).Select(n => n.Name).ToList();
        return names.Count == 1 ? names[0] : $"{string.Join(", ", names.Take(names.Count - 1))} or {names[^1]}";
    }

    private static OperationResult<T> ScopeNotFound<T>() => OperationResult<T>.NotFound("Scope not found.");

    private static OperationResult<T> NotAMember<T>(string parentName)
        => OperationResult<T>.Fail(
            $"The person must be an active member of {parentName} first.", 409, AuthErrorCodes.NotAMember);
}
