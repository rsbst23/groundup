using GroundUp.Core;
using GroundUp.Core.Abstractions;
using GroundUp.Core.Constants;
using GroundUp.Core.Results;
using GroundUp.Core.Scopes;
using GroundUp.Core.Security;
using GroundUp.Events;
using GroundUp.Security.Core;
using GroundUp.Security.Core.Configuration;
using GroundUp.Security.Core.Dtos;
using GroundUp.Security.Core.Entities;
using GroundUp.Security.Events;
using GroundUp.Services;

namespace GroundUp.Security;

/// <summary>
/// <see cref="IAccessGrantService"/> (GU-40). A grant, its recompute (Immediate) or its waiting change (Deferred), and
/// its event are saved in one transaction of the context that holds the grants. The permission is checked at the item's
/// scope through <see cref="IRecordAccessResolver"/>, which holds a permission there as the permission check does; the
/// role and the policy must be usable at that scope (<see cref="IAccessGrantTargets"/>).
/// </summary>
public sealed class AccessGrantService : BaseService, IAccessGrantService
{
    private readonly SecurityOptions _options;
    private readonly IAccessGrantRepository _grants;
    private readonly IAccessGrantUnitOfWork _unitOfWork;
    private readonly IAccessRecompute _recompute;
    private readonly IAccessModeProvider _modes;
    private readonly IRecordAccessResolver _access;
    private readonly IAccessGrantTargets _targets;
    private readonly IScopeLevelRegistry _levels;
    private readonly ITenantContext _tenant;

    /// <summary>Initializes a new instance of the <see cref="AccessGrantService"/> class.</summary>
    public AccessGrantService(
        SecurityOptions options,
        IAccessGrantRepository grants,
        IAccessGrantUnitOfWork unitOfWork,
        IAccessRecompute recompute,
        IAccessModeProvider modes,
        IRecordAccessResolver access,
        IAccessGrantTargets targets,
        IScopeLevelRegistry levels,
        ITenantContext tenant,
        IEventBus eventBus,
        IServiceProvider serviceProvider)
        : base(eventBus, serviceProvider)
    {
        _options = options;
        _grants = grants;
        _unitOfWork = unitOfWork;
        _recompute = recompute;
        _modes = modes;
        _access = access;
        _targets = targets;
        _levels = levels;
        _tenant = tenant;
    }

    /// <inheritdoc />
    public async Task<OperationResult<IReadOnlyList<AccessGrantDto>>> ListAsync(string itemType, Guid itemId, CancellationToken cancellationToken = default)
    {
        var item = await ItemAsync(itemType, itemId, SecurityPermissionKeys.GrantsRead, cancellationToken);
        if (!item.Success)
            return item.AsFailure<IReadOnlyList<AccessGrantDto>>();

        return await _grants.ListForItemAsync(itemType, itemId, cancellationToken);
    }

    /// <inheritdoc />
    public async Task<OperationResult<AccessGrantDto>> GrantAsync(GrantAccessRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var invalid = await ValidateAsync<GrantAccessRequest>(request, cancellationToken);
        if (invalid is not null)
            return invalid.AsFailure<AccessGrantDto>();

        var item = await ItemAsync(request.ItemType, request.ItemId, SecurityPermissionKeys.GrantsCreate, cancellationToken);
        if (!item.Success)
            return item.AsFailure<AccessGrantDto>();

        var (scope, securedType) = item.Data!;
        if (!await _targets.IsRoleUsableAtAsync(request.RoleId, scope, cancellationToken))
            return OperationResult<AccessGrantDto>.FieldFailure(nameof(request.RoleId), "This role cannot be granted here.");
        if (!await _targets.IsPolicyUsableAtAsync(request.PolicyId, scope, cancellationToken))
            return OperationResult<AccessGrantDto>.FieldFailure(nameof(request.PolicyId), "This policy cannot be granted here.");

        var deferred = await _modes.GetRecomputeAsync(securedType, scope, cancellationToken) == RecomputeMode.Deferred;
        var grant = new AccessGrant
        {
            ScopeId = scope.ScopeId,
            ItemType = request.ItemType,
            ItemId = request.ItemId,
            RoleId = request.RoleId,
            PolicyId = request.PolicyId,
        };
        return await SaveAndPublishAsync(
            _unitOfWork,
            async ct =>
            {
                var added = await _grants.AddAsync(grant, ct);
                if (added.Success)
                    await AfterChangeAsync(scope.ScopeId, request.ItemType, request.ItemId, deferred, ct);
                return added;
            },
            g => new AccessGrantedEvent
            {
                TenantId = _tenant.TenantId,
                GrantId = g.Id,
                ItemType = g.ItemType,
                ItemId = g.ItemId,
                ScopeId = g.ScopeId,
                RoleId = g.RoleId,
                PolicyId = g.PolicyId,
                Deferred = deferred,
            },
            cancellationToken);
    }

    /// <inheritdoc />
    public async Task<OperationResult> RevokeAsync(Guid grantId, CancellationToken cancellationToken = default)
    {
        var existing = await _grants.GetAsync(grantId, cancellationToken);
        if (!existing.Success || existing.Data is null)
            return OperationResult.NotFound();

        var grant = existing.Data;
        var item = await ItemAsync(grant.ItemType, grant.ItemId, SecurityPermissionKeys.GrantsDelete, cancellationToken);
        if (!item.Success)
            return item.AsFailure();

        var (scope, securedType) = item.Data!;
        var deferred = await _modes.GetRecomputeAsync(securedType, scope, cancellationToken) == RecomputeMode.Deferred;
        return await SaveAndPublishAsync<AccessRevokedEvent>(
            _unitOfWork,
            async ct =>
            {
                var removed = await _grants.RemoveAsync(grantId, ct);
                if (removed.Success)
                    await AfterChangeAsync(grant.ScopeId, grant.ItemType, grant.ItemId, deferred, ct);
                return removed;
            },
            () => new AccessRevokedEvent
            {
                TenantId = _tenant.TenantId,
                GrantId = grant.Id,
                ItemType = grant.ItemType,
                ItemId = grant.ItemId,
                ScopeId = grant.ScopeId,
                RoleId = grant.RoleId,
                PolicyId = grant.PolicyId,
                Deferred = deferred,
            },
            cancellationToken);
    }

    /// <inheritdoc />
    public async Task<OperationResult<IReadOnlyList<PendingAccessChangeDto>>> PendingAsync(string levelKey, Guid scopeId, CancellationToken cancellationToken = default)
    {
        var allowed = await AtScopeAsync(levelKey, scopeId, SecurityPermissionKeys.GrantsRead, cancellationToken);
        if (!allowed.Success)
            return allowed.AsFailure<IReadOnlyList<PendingAccessChangeDto>>();

        return await _grants.ListPendingAsync(scopeId, cancellationToken);
    }

    /// <inheritdoc />
    public async Task<OperationResult> ApplyAsync(string levelKey, Guid scopeId, CancellationToken cancellationToken = default)
    {
        var allowed = await AtScopeAsync(levelKey, scopeId, SecurityPermissionKeys.GrantsApply, cancellationToken);
        if (!allowed.Success)
            return allowed.AsFailure();

        var result = await SaveAndPublishAsync<AccessApplyRequestedEvent>(
            _unitOfWork,
            _ => Task.FromResult(OperationResult.Ok()),
            () => new AccessApplyRequestedEvent { TenantId = _tenant.TenantId, ScopeId = scopeId },
            cancellationToken);
        return result.Success ? OperationResult.Ok("Applying", 202) : result;
    }

    /// <summary>Immediate: recompute the item and below, in the change's transaction. Deferred: record the waiting change.</summary>
    private async Task AfterChangeAsync(Guid scopeId, string itemType, Guid itemId, bool deferred, CancellationToken cancellationToken)
    {
        if (deferred)
        {
            var pending = await _grants.AddPendingAsync(scopeId, itemType, itemId, cancellationToken);
            if (!pending.Success)
                throw new InvalidOperationException($"The waiting change could not be recorded: {pending.Message}");
        }
        else
        {
            await _recompute.RecomputeAsync(scopeId, itemType, [itemId], cancellationToken);
        }
    }

    /// <summary>The item's scope and secured type, when the item exists and the caller holds <paramref name="permissionKey"/> there.</summary>
    private async Task<OperationResult<(ScopeRef Scope, SecuredType Type)>> ItemAsync(
        string itemType, Guid itemId, string permissionKey, CancellationToken cancellationToken)
    {
        var levelKey = _options.Container(itemType)?.ScopeLevelKey
            ?? _options.SecuredTypes.FirstOrDefault(s => s.UsesRecordGrants && s.ItemType == itemType)?.ScopeLevelKey;
        var securedType = _options.SecuredTypes.FirstOrDefault(s => s.ContainerItemType == itemType || (s.UsesRecordGrants && s.ItemType == itemType));
        if (levelKey is null || securedType is null)
            return OperationResult<(ScopeRef, SecuredType)>.BadRequest($"{itemType} cannot have grants.");

        var scopeId = await _grants.FindItemScopeAsync(itemType, itemId, cancellationToken);
        if (!scopeId.Success)
            return OperationResult<(ScopeRef, SecuredType)>.NotFound();

        var allowed = await AtScopeAsync(levelKey, scopeId.Data, permissionKey, cancellationToken);
        return allowed.Success
            ? OperationResult<(ScopeRef, SecuredType)>.Ok((allowed.Data, securedType))
            : allowed.AsFailure<(ScopeRef, SecuredType)>();
    }

    /// <summary>The scope, when the caller holds <paramref name="permissionKey"/> there; 403 otherwise.</summary>
    private async Task<OperationResult<ScopeRef>> AtScopeAsync(string levelKey, Guid scopeId, string permissionKey, CancellationToken cancellationToken)
    {
        if (_tenant.TenantId == Guid.Empty)
            return OperationResult<ScopeRef>.Fail("A current tenant is required for this operation.", 403, ErrorCodes.TenantRequired);

        var level = await _levels.GetAsync(levelKey, cancellationToken);
        if (level is null)
            return OperationResult<ScopeRef>.NotFound();

        var scope = new ScopeRef(level.Id, scopeId);
        var access = await _access.ResolveAsync(permissionKey, [scope], cancellationToken: cancellationToken);
        return access.For(scope).FeatureHeld
            ? OperationResult<ScopeRef>.Ok(scope)
            : OperationResult<ScopeRef>.Forbidden($"This needs the permission {permissionKey} here.");
    }
}
