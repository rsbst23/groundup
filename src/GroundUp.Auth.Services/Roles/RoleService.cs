using FluentValidation;
using GroundUp.Auth.Core;
using GroundUp.Auth.Core.Dtos;
using GroundUp.Auth.Core.Enums;
using GroundUp.Auth.Data.Abstractions;
using GroundUp.Auth.Services.Events;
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
/// Default <see cref="IRoleService"/>. Permissions are checked by the authorization proxy at the
/// current scope; this class checks the input, the built-in role rules, role usage before a delete,
/// and whether the caller may grant the role made the default.
/// <para>
/// GU-105 task 8: roles are managed at the current scope (the session's scope, else its tenant, else
/// System). Lists and reads show the roles owned at the scope and above it; those owned above are
/// read-only here (Requirement 4.5): change them at their owner scope. A role can be given a policy
/// owned at its scope or above (4.3), and a policy with System-only permissions only when the role is
/// assigned at System (design §5.6).
/// </para>
/// </summary>
internal sealed class RoleService : IRoleService
{
    private readonly ICurrentUser _currentUser;
    private readonly ICurrentScope _currentScope;
    private readonly IScopeLevelRegistry? _levels;
    private readonly IScopeChainService _chains;
    private readonly IRoleRepository _roleRepository;
    private readonly ITenantRepository _tenantRepository;
    private readonly RoleGrantPolicy _rolePolicy;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IValidator<CreateRoleDto> _createValidator;
    private readonly IValidator<UpdateRoleDto> _updateValidator;
    private readonly IPolicyRepository _policyRepository;
    private readonly IPermissionRepository _permissionRepository;
    private readonly PermissionHoldGuard _holdGuard;
    private readonly PermissionCacheVersions _cacheVersions;
    private readonly IEventBus? _eventBus;
    private readonly ILogger<RoleService> _logger;

    /// <summary>
    /// Initializes a new instance of <see cref="RoleService"/>. The event bus is optional: it is present
    /// when the application registered one (<c>AddGroundUpEvents</c>); without it no events are published.
    /// </summary>
    public RoleService(
        ICurrentUser currentUser,
        ICurrentScope currentScope,
        IScopeChainService chains,
        IRoleRepository roleRepository,
        ITenantRepository tenantRepository,
        RoleGrantPolicy rolePolicy,
        IUnitOfWork unitOfWork,
        IValidator<CreateRoleDto> createValidator,
        IValidator<UpdateRoleDto> updateValidator,
        IPolicyRepository policyRepository,
        IPermissionRepository permissionRepository,
        PermissionHoldGuard holdGuard,
        PermissionCacheVersions cacheVersions,
        ILogger<RoleService> logger,
        IEventBus? eventBus = null,
        IScopeLevelRegistry? levels = null)
    {
        _levels = levels;
        _currentUser = currentUser;
        _currentScope = currentScope;
        _chains = chains;
        _roleRepository = roleRepository;
        _tenantRepository = tenantRepository;
        _rolePolicy = rolePolicy;
        _unitOfWork = unitOfWork;
        _createValidator = createValidator;
        _updateValidator = updateValidator;
        _policyRepository = policyRepository;
        _permissionRepository = permissionRepository;
        _holdGuard = holdGuard;
        _cacheVersions = cacheVersions;
        _eventBus = eventBus;
        _logger = logger;
    }

    /// <inheritdoc />
    public async Task<OperationResult<PaginatedData<TenantRoleDto>>> ListAsync(
        FilterParams filterParams,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(filterParams);

        var chain = await CurrentChainAsync(cancellationToken);
        if (!chain.Success)
        {
            return Fail<PaginatedData<TenantRoleDto>, ScopeChain>(chain);
        }

        var page = await _roleRepository.ListAtAsync(chain.Data!, filterParams, cancellationToken);
        if (!page.Success || page.Data is null)
        {
            return Fail<PaginatedData<TenantRoleDto>, PaginatedData<ScopedRoleDto>>(page);
        }

        var scopeId = chain.Data!.Scope.Scope.ScopeId;
        return OperationResult<PaginatedData<TenantRoleDto>>.Ok(new PaginatedData<TenantRoleDto>
        {
            Items = page.Data.Items.Select(r => TenantRoleDto.From(r, scopeId)).ToList(),
            PageNumber = page.Data.PageNumber,
            PageSize = page.Data.PageSize,
            TotalRecords = page.Data.TotalRecords
        });
    }

    /// <inheritdoc />
    public async Task<OperationResult<TenantRoleDto>> GetAsync(Guid roleId, CancellationToken cancellationToken = default)
    {
        var role = await FindVisibleAsync(roleId, cancellationToken);
        return role.Success
            ? OperationResult<TenantRoleDto>.Ok(TenantRoleDto.From(role.Data.Role, role.Data.Chain.Scope.Scope.ScopeId))
            : Fail<TenantRoleDto, (ScopeChain, ScopedRoleDto)>(role);
    }

    /// <inheritdoc />
    public async Task<OperationResult<TenantRoleDto>> CreateAsync(CreateRoleDto request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var chain = await CurrentChainAsync(cancellationToken);
        if (!chain.Success)
        {
            return Fail<TenantRoleDto, ScopeChain>(chain);
        }

        request = request with { Name = Trim(request.Name), Description = TrimToNull(request.Description) };
        var validation = await _createValidator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
        {
            return OperationResult<TenantRoleDto>.BadRequest(
                validation.Errors[0].ErrorMessage, validation.Errors.Select(e => e.ErrorMessage).ToList());
        }

        if (request.RoleType is not (RoleType.Application or RoleType.Workspace))
        {
            return OperationResult<TenantRoleDto>.BadRequest("A role's type must be Application or Workspace.");
        }

        // The repository makes the current scope the owner; the role is assigned at its level, or at a
        // level below it when asked (GU-105, agreed with Rob in task 10)
        var scope = chain.Data!.Scope;
        var assignable = await AssignableLevelAsync(request.AssignableLevelKey, scope, cancellationToken);
        if (!assignable.Success || assignable.Data is null)
        {
            return OperationResult<TenantRoleDto>.Fail(assignable.Message, assignable.StatusCode, assignable.ErrorCode);
        }

        var newRole = new RoleDto(Guid.Empty, request.Name, request.Description, request.RoleType, scope.Scope.ScopeId, IsSystem: false);
        var added = assignable.Data.Id == scope.Scope.LevelId
            ? await _roleRepository.AddAsync(newRole, cancellationToken)
            : await _roleRepository.AddAssignableAtAsync(newRole, assignable.Data.Id, cancellationToken);
        if (!added.Success || added.Data is null)
        {
            return added.StatusCode == 409
                ? NameTaken<TenantRoleDto>(request.Name)
                : Fail<TenantRoleDto, RoleDto>(added);
        }

        await PublishSafelyAsync(new EntityCreatedEvent<RoleDto> { Entity = added.Data, TenantId = scope.Scope.ScopeId, UserId = _currentUser.UserId }, cancellationToken);
        _logger.LogInformation("Role {RoleId} created at scope {ScopeId} by {CallerId}", added.Data.Id, scope.Scope.ScopeId, _currentUser.UserId);
        return OperationResult<TenantRoleDto>.Ok(
            TenantRoleDto.From(added.Data, isDefault: false) with
            {
                OwnerLevelKey = scope.LevelKey,
                OwnerScopeId = scope.Scope.ScopeId,
                OwnerName = scope.Name,
                AssignableLevelKey = assignable.Data.Key
            },
            "Created", 201);
    }

    /// <inheritdoc />
    public async Task<OperationResult<TenantRoleDto>> UpdateAsync(
        Guid roleId,
        UpdateRoleDto request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var role = await FindWritableAsync(roleId, cancellationToken);
        if (!role.Success)
        {
            return Fail<TenantRoleDto, WritableRole>(role);
        }

        request = request with { Name = Trim(request.Name), Description = TrimToNull(request.Description) };
        var validation = await _updateValidator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
        {
            return OperationResult<TenantRoleDto>.BadRequest(
                validation.Errors[0].ErrorMessage, validation.Errors.Select(e => e.ErrorMessage).ToList());
        }

        var existing = role.Data!.Role;
        // A built-in Admin is one role shared by every scope of its level (GU-105), so a scope cannot
        // change it: not its name and not its description
        if (existing.IsSystem)
        {
            return OperationResult<TenantRoleDto>.Fail(
                $"The built-in role '{existing.Name}' is shared by every organization and cannot be changed.",
                409, AuthErrorCodes.RoleIsBuiltIn);
        }

        var updated = await _roleRepository.UpdateAsync(
            roleId, existing with { Name = request.Name, Description = request.Description }, cancellationToken);
        if (!updated.Success || updated.Data is null)
        {
            return updated.StatusCode == 409
                ? NameTaken<TenantRoleDto>(request.Name)
                : Fail<TenantRoleDto, RoleDto>(updated);
        }

        var scopeId = role.Data.Chain.Scope.Scope.ScopeId;
        await PublishSafelyAsync(new EntityUpdatedEvent<RoleDto> { Entity = updated.Data, TenantId = scopeId, UserId = _currentUser.UserId }, cancellationToken);
        _logger.LogInformation("Role {RoleId} updated at scope {ScopeId} by {CallerId}", roleId, scopeId, _currentUser.UserId);

        var fresh = await _roleRepository.GetAtAsync(roleId, role.Data.Chain, cancellationToken);
        return fresh is { Success: true, Data: not null }
            ? OperationResult<TenantRoleDto>.Ok(TenantRoleDto.From(fresh.Data, scopeId))
            : OperationResult<TenantRoleDto>.Ok(TenantRoleDto.From(updated.Data, isDefault: false));
    }

    /// <inheritdoc />
    public async Task<OperationResult> DeleteAsync(Guid roleId, CancellationToken cancellationToken = default)
    {
        var role = await FindWritableAsync(roleId, cancellationToken);
        if (!role.Success)
        {
            return OperationResult.Fail(role.Message, role.StatusCode, role.ErrorCode);
        }

        var existing = role.Data!.Role;
        if (existing.IsSystem)
        {
            return OperationResult.Fail($"The built-in role '{existing.Name}' cannot be deleted.", 409, AuthErrorCodes.RoleIsBuiltIn);
        }

        OperationResult transaction;
        try
        {
            // The usage check and the delete run in one transaction, and the foreign keys back the
            // check up: a grant committed in between makes the delete fail instead of being lost
            transaction = await _unitOfWork.ExecuteInTransactionAsync(async ct =>
            {
                var usage = await _roleRepository.GetUsageAsync(roleId, ct);
                if (!usage.Success || usage.Data is null)
                {
                    throw new AbortException(OperationResult.Fail(usage.Message, usage.StatusCode, usage.ErrorCode));
                }

                if (!usage.Data.IsUnused)
                {
                    throw new AbortException(OperationResult.Fail(
                        $"The role '{existing.Name}' is in use and cannot be deleted.",
                        409, AuthErrorCodes.RoleInUse, UsageReasons(usage.Data)));
                }

                var deleted = await _roleRepository.DeleteAsync(roleId, ct);
                if (!deleted.Success)
                {
                    throw new AbortException(deleted.StatusCode == 409
                        ? OperationResult.Fail(
                            $"The role '{existing.Name}' was given to a member or used while it was being deleted. Try again.",
                            409, AuthErrorCodes.RoleInUse)
                        : deleted);
                }
            }, cancellationToken);
        }
        catch (AbortException abort)
        {
            return abort.Result;
        }

        if (!transaction.Success)
        {
            return transaction;
        }

        var scopeId = role.Data.Chain.Scope.Scope.ScopeId;
        await PublishSafelyAsync(new EntityDeletedEvent<RoleDto> { EntityId = roleId, TenantId = scopeId, UserId = _currentUser.UserId }, cancellationToken);
        _logger.LogInformation("Role {RoleId} deleted from scope {ScopeId} by {CallerId}", roleId, scopeId, _currentUser.UserId);
        return OperationResult.Ok();
    }

    /// <inheritdoc />
    public async Task<OperationResult<TenantRoleDto?>> GetDefaultAsync(CancellationToken cancellationToken = default)
    {
        var chain = await CurrentChainAsync(cancellationToken);
        if (!chain.Success)
        {
            return Fail<TenantRoleDto?, ScopeChain>(chain);
        }

        // Only an organization has a default role for new members
        if (chain.Data!.Scope.LevelKey != ScopeLevelKeys.Tenant)
        {
            return OperationResult<TenantRoleDto?>.Ok(null);
        }

        var tenantId = chain.Data.Scope.Scope.ScopeId;
        var defaultRoleId = await _tenantRepository.GetDefaultRoleIdAsync(tenantId, cancellationToken);
        if (!defaultRoleId.Success)
        {
            return OperationResult<TenantRoleDto?>.Fail(defaultRoleId.Message, defaultRoleId.StatusCode, defaultRoleId.ErrorCode);
        }

        if (defaultRoleId.Data is not { } roleId)
        {
            return OperationResult<TenantRoleDto?>.Ok(null);
        }

        var role = await _roleRepository.GetAtAsync(roleId, chain.Data, cancellationToken);
        if (!role.Success || role.Data is null)
        {
            // Only possible with hand-edited data: the foreign key keeps the role, but it is not visible here
            _logger.LogWarning("The default role {RoleId} of tenant {TenantId} is not visible in it", roleId, tenantId);
            return OperationResult<TenantRoleDto?>.Ok(null);
        }

        return OperationResult<TenantRoleDto?>.Ok(TenantRoleDto.From(role.Data, tenantId) with { IsDefault = true });
    }

    /// <inheritdoc />
    public async Task<OperationResult<TenantRoleDto>> SetDefaultAsync(Guid roleId, CancellationToken cancellationToken = default)
    {
        // A role owned above the organization may be its default (GU-105 G1): the organization's
        // setting changes, not the role
        var visible = await FindVisibleAsync(roleId, cancellationToken);
        if (!visible.Success)
        {
            return Fail<TenantRoleDto, (ScopeChain, ScopedRoleDto)>(visible);
        }

        var (chain, role) = visible.Data;
        if (chain.Scope.LevelKey != ScopeLevelKeys.Tenant)
        {
            return OperationResult<TenantRoleDto>.BadRequest("Only an organization has a default role for new members.");
        }

        if (role.IsBuiltIn)
        {
            return OperationResult<TenantRoleDto>.Fail(
                $"The built-in role '{role.Name}' cannot be the default role.", 409, AuthErrorCodes.RoleIsBuiltIn);
        }

        if (role.AssignableLevelKey != ScopeLevelKeys.Tenant)
        {
            return OperationResult<TenantRoleDto>.Fail(
                $"The role '{role.Name}' is assigned at the {role.AssignableLevelKey} level, not to members of an organization.",
                400, AuthErrorCodes.RoleNotAssignableHere);
        }

        // Making a role the default grants it to future members, so the caller must be allowed to grant it
        var tenantId = chain.Scope.Scope.ScopeId;
        var existing = ToRoleDto(role, tenantId);
        var allowed = await _rolePolicy.CheckAsync(
            _currentUser.UserId, Guid.Empty, existing, chain.Scope.Scope, RoleChange.Assign, RoleAssignmentSource.DefaultRole, cancellationToken);
        if (!allowed.Success)
        {
            return OperationResult<TenantRoleDto>.Fail(allowed.Message, allowed.StatusCode, allowed.ErrorCode, allowed.Errors);
        }

        var set = await _tenantRepository.SetDefaultRoleIdAsync(tenantId, roleId, cancellationToken);
        if (!set.Success)
        {
            return OperationResult<TenantRoleDto>.Fail(set.Message, set.StatusCode, set.ErrorCode, set.Errors);
        }

        await PublishSafelyAsync(new EntityUpdatedEvent<RoleDto> { Entity = existing, TenantId = tenantId, UserId = _currentUser.UserId }, cancellationToken);
        _logger.LogInformation("Role {RoleId} made the default role of tenant {TenantId} by {CallerId}", roleId, tenantId, _currentUser.UserId);
        return OperationResult<TenantRoleDto>.Ok(TenantRoleDto.From(role, tenantId) with { IsDefault = true });
    }

    /// <inheritdoc />
    public async Task<OperationResult> ClearDefaultAsync(CancellationToken cancellationToken = default)
    {
        var chain = await CurrentChainAsync(cancellationToken);
        if (!chain.Success)
        {
            return OperationResult.Fail(chain.Message, chain.StatusCode, chain.ErrorCode);
        }

        if (chain.Data!.Scope.LevelKey != ScopeLevelKeys.Tenant)
        {
            return OperationResult.Ok();
        }

        var tenantId = chain.Data.Scope.Scope.ScopeId;
        var current = await _tenantRepository.GetDefaultRoleIdAsync(tenantId, cancellationToken);
        if (!current.Success)
        {
            return OperationResult.Fail(current.Message, current.StatusCode, current.ErrorCode);
        }

        if (current.Data is not { } previousRoleId)
        {
            return OperationResult.Ok();
        }

        var cleared = await _tenantRepository.SetDefaultRoleIdAsync(tenantId, null, cancellationToken);
        if (!cleared.Success)
        {
            return cleared;
        }

        var previous = await _roleRepository.FindByIdAnyTenantAsync(previousRoleId, tenantId, cancellationToken);
        if (previous.Success && previous.Data is not null)
        {
            await PublishSafelyAsync(new EntityUpdatedEvent<RoleDto> { Entity = previous.Data, TenantId = tenantId, UserId = _currentUser.UserId }, cancellationToken);
        }

        _logger.LogInformation("Default role of tenant {TenantId} cleared by {CallerId}", tenantId, _currentUser.UserId);
        return OperationResult.Ok();
    }

    // ── Policies (GU-96) ──────────────────────────────────────────

    /// <inheritdoc />
    public async Task<OperationResult<List<PolicyDto>>> GetPoliciesAsync(Guid roleId, CancellationToken cancellationToken = default)
    {
        var role = await FindVisibleAsync(roleId, cancellationToken);
        if (!role.Success)
        {
            return Fail<List<PolicyDto>, (ScopeChain, ScopedRoleDto)>(role);
        }

        if (role.Data.Role.IsBuiltIn)
        {
            return OperationResult<List<PolicyDto>>.Ok([]);
        }

        var policies = await _roleRepository.GetPoliciesForRoleAsync(roleId, role.Data.Chain, cancellationToken);
        return policies.Success && policies.Data is not null
            ? OperationResult<List<PolicyDto>>.Ok(policies.Data.OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase).ToList())
            : policies;
    }

    /// <inheritdoc />
    public async Task<OperationResult<RolePolicyDto>> AttachPolicyAsync(Guid roleId, Guid policyId, CancellationToken cancellationToken = default)
    {
        var role = await FindWritableAsync(roleId, cancellationToken);
        if (!role.Success)
        {
            return Fail<RolePolicyDto, WritableRole>(role);
        }

        if (role.Data!.Role.IsSystem)
        {
            return BuiltInPolicies<RolePolicyDto>(role.Data.Role);
        }

        // A policy owned at the role's scope or above (Requirement 4.3); others are 404
        var policy = await _policyRepository.GetDetailAsync(policyId, role.Data.Chain, cancellationToken);
        if (!policy.Success || policy.Data is null)
        {
            return OperationResult<RolePolicyDto>.NotFound("Policy not found.");
        }

        // Design §5.6: System-only permissions reach only roles assigned at System
        var systemOnly = policy.Data.Permissions
            .Where(p => PermissionKeysAuth.SystemOnly.Contains(p.Key))
            .Select(p => p.Key)
            .Order(StringComparer.Ordinal)
            .ToList();
        if (systemOnly.Count > 0 && role.Data.Scoped.AssignableLevelKey != ScopeLevelKeys.System)
        {
            return OperationResult<RolePolicyDto>.BadRequest(
                $"The policy '{policy.Data.Name}' has permissions reserved for the system; only a role assigned at System can have it.",
                systemOnly);
        }

        // Only the policy's Allow keys grant anything; a Deny restricts and needs no hold (GU-103)
        var held = await _holdGuard.CheckHoldsAsync(
            _currentUser.UserId,
            policy.Data.Permissions.Where(p => p.Effect == PermissionEffect.Allow).Select(p => p.Key),
            cancellationToken);
        if (!held.Success)
        {
            return OperationResult<RolePolicyDto>.Fail(held.Message, held.StatusCode, held.ErrorCode, held.Errors);
        }

        var attached = await _roleRepository.AssignPolicyAsync(roleId, policyId, role.Data.Chain, cancellationToken);
        if (!attached.Success || attached.Data is null)
        {
            return attached;
        }

        if (attached.StatusCode == 201)
        {
            // The role is owned at the current scope: its version reaches every holder at or below it
            var scopeId = role.Data.Chain.Scope.Scope.ScopeId;
            _cacheVersions.Bump(scopeId);
            await PublishSafelyAsync(new EntityCreatedEvent<RolePolicyDto> { Entity = attached.Data, TenantId = scopeId, UserId = _currentUser.UserId }, cancellationToken);
            _logger.LogInformation(
                "Policy {PolicyId} attached to role {RoleId} at scope {ScopeId} by {CallerId}", policyId, roleId, scopeId, _currentUser.UserId);
        }

        return attached;
    }

    /// <inheritdoc />
    public async Task<OperationResult> DetachPolicyAsync(Guid roleId, Guid policyId, CancellationToken cancellationToken = default)
    {
        var role = await FindWritableAsync(roleId, cancellationToken);
        if (!role.Success)
        {
            return OperationResult.Fail(role.Message, role.StatusCode, role.ErrorCode);
        }

        if (role.Data!.Role.IsSystem)
        {
            var refused = BuiltInPolicies<RolePolicyDto>(role.Data.Role);
            return OperationResult.Fail(refused.Message, refused.StatusCode, refused.ErrorCode);
        }

        // GU-103: detaching lifts the policy's Denies for the role's holders, so the caller must hold
        // the denied keys (a policy not visible here is left to the removal's 404)
        var policy = await _policyRepository.GetDetailAsync(policyId, role.Data.Chain, cancellationToken);
        if (policy is { Success: true, Data: not null })
        {
            var lift = await _holdGuard.CheckCanLiftDeniesAsync(
                _currentUser.UserId,
                policy.Data.Permissions.Where(p => p.Effect == PermissionEffect.Deny).Select(p => p.Key),
                cancellationToken);
            if (!lift.Success)
            {
                return lift;
            }
        }

        var removed = await _roleRepository.RemovePolicyAsync(roleId, policyId, cancellationToken);
        if (!removed.Success || removed.Data is null)
        {
            return OperationResult.Fail(removed.Message, removed.StatusCode, removed.ErrorCode);
        }

        var scopeId = role.Data.Chain.Scope.Scope.ScopeId;
        _cacheVersions.Bump(scopeId);
        await PublishSafelyAsync(new EntityDeletedEvent<RolePolicyDto> { EntityId = removed.Data.Id, TenantId = scopeId, UserId = _currentUser.UserId }, cancellationToken);
        _logger.LogInformation(
            "Policy {PolicyId} detached from role {RoleId} at scope {ScopeId} by {CallerId}", policyId, roleId, scopeId, _currentUser.UserId);
        return OperationResult.Ok();
    }

    /// <inheritdoc />
    public async Task<OperationResult<RolePermissionsDto>> GetPermissionsAsync(Guid roleId, CancellationToken cancellationToken = default)
    {
        var role = await FindVisibleAsync(roleId, cancellationToken);
        if (!role.Success)
        {
            return Fail<RolePermissionsDto, (ScopeChain, ScopedRoleDto)>(role);
        }

        if (role.Data.Role.IsBuiltIn)
        {
            return OperationResult<RolePermissionsDto>.Ok(new RolePermissionsDto(roleId, AllPermissions: true, []));
        }

        var grants = await _roleRepository.GetPermissionGrantsAsync(roleId, cancellationToken);
        if (!grants.Success || grants.Data is null)
        {
            return OperationResult<RolePermissionsDto>.Fail(grants.Message, grants.StatusCode, grants.ErrorCode);
        }

        var keys = grants.Data.Select(g => g.PermissionKey).Distinct(StringComparer.Ordinal).ToList();
        var catalogue = await _permissionRepository.GetByKeysAsync(keys, cancellationToken);
        var byKey = (catalogue.Data ?? []).ToDictionary(p => p.Key, StringComparer.Ordinal);

        var permissions = grants.Data
            .GroupBy(g => g.PermissionKey, StringComparer.Ordinal)
            .OrderBy(g => g.Key, StringComparer.Ordinal)
            .Select(g =>
            {
                var known = byKey.GetValueOrDefault(g.Key);
                List<EntityRefDto> By(PermissionEffect effect) => g
                    .Where(x => x.Effect == effect)
                    .OrderBy(x => x.PolicyName, StringComparer.OrdinalIgnoreCase)
                    .Select(x => new EntityRefDto(x.PolicyId, x.PolicyName))
                    .ToList();

                return new RolePermissionDto(
                    g.Key,
                    known?.Name ?? g.Key,
                    known?.Module ?? string.Empty,
                    By(PermissionEffect.Allow),
                    By(PermissionEffect.Deny));
            })
            .ToList();

        return OperationResult<RolePermissionsDto>.Ok(new RolePermissionsDto(roleId, AllPermissions: false, permissions));
    }

    private static OperationResult<T> BuiltInPolicies<T>(RoleDto role)
        => OperationResult<T>.Fail(
            $"The built-in role '{role.Name}' passes every permission check; its policies cannot be changed.",
            409, AuthErrorCodes.RoleIsBuiltIn);

    // ── Helpers ───────────────────────────────────────────────────

    /// <summary>A role that may be changed at the current scope, with the scope's chain and the scoped view.</summary>
    private sealed record WritableRole(ScopeChain Chain, ScopedRoleDto Scoped, RoleDto Role);

    /// <summary>
    /// The level a new role is assigned at: <paramref name="levelKey"/> when given (the scope's level
    /// or a level below it), else the scope's own level; 400 for an unknown level or one not below.
    /// </summary>
    private async Task<OperationResult<GroundUp.Core.Dtos.Scopes.ScopeLevelDto>> AssignableLevelAsync(
        string? levelKey, ScopeNode scope, CancellationToken cancellationToken)
    {
        var own = new GroundUp.Core.Dtos.Scopes.ScopeLevelDto(scope.Scope.LevelId, scope.LevelKey, scope.LevelKey, null, null, false, false, 0);
        if (string.IsNullOrWhiteSpace(levelKey) || levelKey.Trim() == scope.LevelKey)
        {
            return OperationResult<GroundUp.Core.Dtos.Scopes.ScopeLevelDto>.Ok(own);
        }

        var level = _levels is null ? null : await _levels.GetAsync(levelKey.Trim(), cancellationToken);
        if (level is null)
        {
            return OperationResult<GroundUp.Core.Dtos.Scopes.ScopeLevelDto>.BadRequest($"Unknown level '{levelKey.Trim()}'.");
        }

        // Walk up the level tree from the requested level; the scope's level must be above it
        var parentId = level.ParentLevelId;
        for (var depth = 0; parentId is { } id && depth < 32; depth++)
        {
            if (id == scope.Scope.LevelId)
            {
                return OperationResult<GroundUp.Core.Dtos.Scopes.ScopeLevelDto>.Ok(level);
            }

            parentId = (await _levels!.GetAsync(id, cancellationToken))?.ParentLevelId;
        }

        return OperationResult<GroundUp.Core.Dtos.Scopes.ScopeLevelDto>.BadRequest(
            $"A role created here is assigned at the {scope.LevelKey} level or a level below it, not at '{level.Key}'.");
    }

    /// <summary>The current scope's chain; 404 when there is no current scope (levels not synced) or it does not exist.</summary>
    private async Task<OperationResult<ScopeChain>> CurrentChainAsync(CancellationToken cancellationToken)
    {
        var scope = await _currentScope.GetAsync(cancellationToken);
        var chain = scope is { } s ? await _chains.GetChainAsync(s, cancellationToken) : null;
        return chain is null
            ? OperationResult<ScopeChain>.NotFound("Scope not found.")
            : OperationResult<ScopeChain>.Ok(chain);
    }

    /// <summary>A role visible at the current scope (owned there or above); 404 otherwise.</summary>
    private async Task<OperationResult<(ScopeChain Chain, ScopedRoleDto Role)>> FindVisibleAsync(Guid roleId, CancellationToken cancellationToken)
    {
        var chain = await CurrentChainAsync(cancellationToken);
        if (!chain.Success)
        {
            return OperationResult<(ScopeChain, ScopedRoleDto)>.Fail(chain.Message, chain.StatusCode, chain.ErrorCode);
        }

        var role = await _roleRepository.GetAtAsync(roleId, chain.Data!, cancellationToken);
        return role is { Success: true, Data: not null }
            ? OperationResult<(ScopeChain, ScopedRoleDto)>.Ok((chain.Data!, role.Data))
            : OperationResult<(ScopeChain, ScopedRoleDto)>.NotFound("Role not found.");
    }

    /// <summary>
    /// A role the current scope may change: owned here, or a built-in Admin (whose own rules refuse
    /// most changes). A role owned above is 403: it is changed at its owner scope (Requirement 4.5).
    /// </summary>
    private async Task<OperationResult<WritableRole>> FindWritableAsync(Guid roleId, CancellationToken cancellationToken)
    {
        var visible = await FindVisibleAsync(roleId, cancellationToken);
        if (!visible.Success)
        {
            return OperationResult<WritableRole>.Fail(visible.Message, visible.StatusCode, visible.ErrorCode);
        }

        var (chain, scoped) = visible.Data;
        if (scoped.IsInherited && !scoped.IsBuiltIn)
        {
            return OperationResult<WritableRole>.Forbidden(
                $"The role '{scoped.Name}' belongs to {scoped.OwnerName}. Change it there.");
        }

        return OperationResult<WritableRole>.Ok(new WritableRole(chain, scoped, ToRoleDto(scoped, chain.Scope.Scope.ScopeId)));
    }

    /// <summary>The bridge's form of a role at a scope: <c>TenantId</c> is the scope for a built-in Admin, else the owner.</summary>
    private static RoleDto ToRoleDto(ScopedRoleDto role, Guid scopeId)
        => new(role.Id, role.Name, role.Description, role.RoleType, role.IsBuiltIn ? scopeId : role.OwnerScopeId, role.IsBuiltIn);

    private static List<string> UsageReasons(RoleUsageDto usage)
    {
        var reasons = new List<string>();
        if (usage.Holders > 0)
        {
            reasons.Add($"Held by {Count(usage.Holders, "member", "members")}.");
        }

        if (usage.PendingInvitations > 0)
        {
            reasons.Add($"Used by {Count(usage.PendingInvitations, "pending or expired invitation", "pending or expired invitations")}.");
        }

        if (usage.ActiveJoinLinks > 0)
        {
            reasons.Add($"Used by {Count(usage.ActiveJoinLinks, "active join link", "active join links")}.");
        }

        if (usage.IsTenantDefault)
        {
            reasons.Add("It is the organization's default role for new members.");
        }

        return reasons;
    }

    private static string Count(int count, string one, string many) => $"{count} {(count == 1 ? one : many)}";

    private static string Trim(string? value) => (value ?? string.Empty).Trim();

    private static string? TrimToNull(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static OperationResult<T> NameTaken<T>(string name)
        => OperationResult<T>.Fail($"A role named '{name}' already exists here.", 409, AuthErrorCodes.RoleNameTaken);

    private static OperationResult<T> Fail<T, TSource>(OperationResult<TSource> source)
        => OperationResult<T>.Fail(source.Message, source.StatusCode, source.ErrorCode, source.Errors);

    private Task PublishSafelyAsync<TEvent>(TEvent @event, CancellationToken cancellationToken)
        where TEvent : IEvent
        => SafeEventPublisher.PublishAsync(_eventBus, _logger, @event, cancellationToken);

    /// <summary>Stops the transaction with a business result; it rolls back.</summary>
    private sealed class AbortException(OperationResult result) : Exception(result.Message)
    {
        public OperationResult Result { get; } = result;
    }
}
