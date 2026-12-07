using FluentValidation;
using GroundUp.Auth.Core;
using GroundUp.Auth.Core.Dtos;
using GroundUp.Auth.Core.Enums;
using GroundUp.Auth.Data.Abstractions;
using GroundUp.Auth.Services.Events;
using GroundUp.Auth.Services.Roles;
using GroundUp.Core;
using GroundUp.Core.Abstractions;
using GroundUp.Core.Models;
using GroundUp.Core.Results;
using GroundUp.Core.Scopes;
using GroundUp.Data.Abstractions;
using GroundUp.Events;
using Microsoft.Extensions.Logging;

namespace GroundUp.Auth.Services.Policies;

/// <summary>
/// Default <see cref="IPolicyService"/>. Permissions are checked by the authorization proxy at the
/// current scope; this class checks the input, the permission keys, the escalation guard and policy
/// usage, bumps the owner scope's permission cache version after changes, and publishes events.
/// <para>
/// GU-105 task 8: policies are managed at the current scope. Lists and reads show the policies owned
/// at the scope and above it; those owned above are read-only here (Requirement 4.5). System-only
/// permissions can be put only in policies owned at System (design §5.6).
/// </para>
/// </summary>
internal sealed class PolicyService : IPolicyService
{
    private readonly ICurrentUser _currentUser;
    private readonly ICurrentScope _currentScope;
    private readonly IScopeChainService _chains;
    private readonly IPolicyRepository _policyRepository;
    private readonly IPermissionRepository _permissionRepository;
    private readonly PermissionHoldGuard _holdGuard;
    private readonly PermissionCacheVersions _cacheVersions;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IValidator<CreatePolicyDto> _createValidator;
    private readonly IValidator<UpdatePolicyDto> _updateValidator;
    private readonly IValidator<SetPolicyPermissionsDto> _setPermissionsValidator;
    private readonly IEventBus? _eventBus;
    private readonly ILogger<PolicyService> _logger;

    /// <summary>
    /// Initializes a new instance of <see cref="PolicyService"/>. The event bus is optional: without
    /// one no events are published (the cache version is bumped either way).
    /// </summary>
    public PolicyService(
        ICurrentUser currentUser,
        ICurrentScope currentScope,
        IScopeChainService chains,
        IPolicyRepository policyRepository,
        IPermissionRepository permissionRepository,
        PermissionHoldGuard holdGuard,
        PermissionCacheVersions cacheVersions,
        IUnitOfWork unitOfWork,
        IValidator<CreatePolicyDto> createValidator,
        IValidator<UpdatePolicyDto> updateValidator,
        IValidator<SetPolicyPermissionsDto> setPermissionsValidator,
        ILogger<PolicyService> logger,
        IEventBus? eventBus = null)
    {
        _currentUser = currentUser;
        _currentScope = currentScope;
        _chains = chains;
        _policyRepository = policyRepository;
        _permissionRepository = permissionRepository;
        _holdGuard = holdGuard;
        _cacheVersions = cacheVersions;
        _unitOfWork = unitOfWork;
        _createValidator = createValidator;
        _updateValidator = updateValidator;
        _setPermissionsValidator = setPermissionsValidator;
        _eventBus = eventBus;
        _logger = logger;
    }

    /// <inheritdoc />
    public async Task<OperationResult<PaginatedData<PermissionDto>>> ListCatalogAsync(
        FilterParams filterParams,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(filterParams);
        return await _permissionRepository.ListCatalogAsync(filterParams, cancellationToken);
    }

    /// <inheritdoc />
    public Task<OperationResult<List<string>>> GetModulesAsync(CancellationToken cancellationToken = default)
        => _permissionRepository.ListModulesAsync(cancellationToken);

    /// <inheritdoc />
    public async Task<OperationResult<PaginatedData<TenantPolicyDto>>> ListAsync(
        FilterParams filterParams,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(filterParams);

        var chain = await CurrentChainAsync(cancellationToken);
        if (!chain.Success)
        {
            return OperationResult<PaginatedData<TenantPolicyDto>>.Fail(chain.Message, chain.StatusCode, chain.ErrorCode);
        }

        var page = await _policyRepository.ListAtAsync(chain.Data!, filterParams, cancellationToken);
        if (!page.Success || page.Data is null)
        {
            return OperationResult<PaginatedData<TenantPolicyDto>>.Fail(page.Message, page.StatusCode, page.ErrorCode);
        }

        return OperationResult<PaginatedData<TenantPolicyDto>>.Ok(new PaginatedData<TenantPolicyDto>
        {
            Items = page.Data.Items.Select(TenantPolicyDto.From).ToList(),
            PageNumber = page.Data.PageNumber,
            PageSize = page.Data.PageSize,
            TotalRecords = page.Data.TotalRecords
        });
    }

    /// <inheritdoc />
    public async Task<OperationResult<PolicyDetailDto>> GetAsync(Guid policyId, CancellationToken cancellationToken = default)
    {
        var chain = await CurrentChainAsync(cancellationToken);
        if (!chain.Success)
        {
            return OperationResult<PolicyDetailDto>.Fail(chain.Message, chain.StatusCode, chain.ErrorCode);
        }

        var detail = await _policyRepository.GetDetailAsync(policyId, chain.Data!, cancellationToken);
        return detail is { Success: true, Data: not null }
            ? detail
            : OperationResult<PolicyDetailDto>.NotFound("Policy not found.");
    }

    /// <inheritdoc />
    public async Task<OperationResult<PolicyDetailDto>> CreateAsync(CreatePolicyDto request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var chain = await CurrentChainAsync(cancellationToken);
        if (!chain.Success)
        {
            return OperationResult<PolicyDetailDto>.Fail(chain.Message, chain.StatusCode, chain.ErrorCode);
        }

        var scopeId = chain.Data!.Scope.Scope.ScopeId;

        request = request with { Name = Trim(request.Name), Description = TrimToNull(request.Description) };
        var validation = await _createValidator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
        {
            return OperationResult<PolicyDetailDto>.BadRequest(
                validation.Errors[0].ErrorMessage, validation.Errors.Select(e => e.ErrorMessage).ToList());
        }

        var permissions = await ResolveEntriesAsync(
            request.PermissionKeys, request.DeniedPermissionKeys, AllowsSystemOnly(chain.Data), cancellationToken);
        if (!permissions.Success)
        {
            return OperationResult<PolicyDetailDto>.Fail(permissions.Message, permissions.StatusCode, permissions.ErrorCode, permissions.Errors);
        }

        // Only an Allow grants anything; a Deny restricts and needs no hold (GU-103 D7)
        var held = await _holdGuard.CheckHoldsAsync(
            _currentUser.UserId, permissions.Data!.Where(p => p.Effect == PermissionEffect.Allow).Select(p => p.Key), cancellationToken);
        if (!held.Success)
        {
            return OperationResult<PolicyDetailDto>.Fail(held.Message, held.StatusCode, held.ErrorCode, held.Errors);
        }

        PolicyDto? created = null;
        PolicyPermissionChangesDto? links = null;
        OperationResult transaction;
        try
        {
            transaction = await _unitOfWork.ExecuteInTransactionAsync(async ct =>
            {
                var added = await _policyRepository.AddAsync(
                    new PolicyDto(Guid.Empty, request.Name, request.Description, scopeId), ct);
                if (!added.Success || added.Data is null)
                {
                    throw new AbortException(added.StatusCode == 409
                        ? NameTaken(request.Name)
                        : OperationResult.Fail(added.Message, added.StatusCode, added.ErrorCode));
                }

                created = added.Data;
                if (permissions.Data.Count == 0)
                {
                    return;
                }

                var replaced = await _policyRepository.ReplacePermissionsAsync(created.Id, ToTarget(permissions.Data), ct);
                if (!replaced.Success || replaced.Data is null)
                {
                    throw new AbortException(OperationResult.Fail(replaced.Message, replaced.StatusCode, replaced.ErrorCode));
                }

                links = replaced.Data;
            }, cancellationToken);
        }
        catch (AbortException abort)
        {
            return OperationResult<PolicyDetailDto>.Fail(abort.Result.Message, abort.Result.StatusCode, abort.Result.ErrorCode, abort.Result.Errors);
        }

        if (!transaction.Success || created is null)
        {
            return transaction.StatusCode == 409
                ? FailFrom<PolicyDetailDto>(NameTaken(request.Name))
                : OperationResult<PolicyDetailDto>.Fail(transaction.Message, transaction.StatusCode, transaction.ErrorCode);
        }

        // A new policy is used by no role yet, so nobody's permissions changed; no cache bump needed
        await PublishAsync(new EntityCreatedEvent<PolicyDto> { Entity = created, TenantId = scopeId, UserId = _currentUser.UserId }, cancellationToken);
        await PublishLinkEventsAsync(links, scopeId, cancellationToken);
        _logger.LogInformation("Policy {PolicyId} created at scope {ScopeId} by {CallerId}", created.Id, scopeId, _currentUser.UserId);

        var detail = await _policyRepository.GetDetailAsync(created.Id, cancellationToken);
        return detail.Success && detail.Data is not null
            ? OperationResult<PolicyDetailDto>.Ok(detail.Data, "Created", 201)
            : OperationResult<PolicyDetailDto>.Fail(detail.Message, detail.StatusCode, detail.ErrorCode);
    }

    /// <inheritdoc />
    public async Task<OperationResult<PolicyDetailDto>> UpdateAsync(
        Guid policyId,
        UpdatePolicyDto request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var writable = await FindWritableDetailAsync(policyId, cancellationToken);
        if (!writable.Success)
        {
            return FailFrom<PolicyDetailDto, WritablePolicy>(writable);
        }

        var existing = OperationResult<PolicyDetailDto>.Ok(writable.Data!.Detail);

        request = request with { Name = Trim(request.Name), Description = TrimToNull(request.Description) };
        var validation = await _updateValidator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
        {
            return OperationResult<PolicyDetailDto>.BadRequest(
                validation.Errors[0].ErrorMessage, validation.Errors.Select(e => e.ErrorMessage).ToList());
        }

        var tenantId = writable.Data.ScopeId;
        var updated = await _policyRepository.UpdateAsync(
            policyId, new PolicyDto(policyId, request.Name, request.Description, tenantId), cancellationToken);
        if (!updated.Success || updated.Data is null)
        {
            return updated.StatusCode == 409
                ? FailFrom<PolicyDetailDto>(NameTaken(request.Name))
                : OperationResult<PolicyDetailDto>.Fail(updated.Message, updated.StatusCode, updated.ErrorCode);
        }

        await PublishAsync(new EntityUpdatedEvent<PolicyDto> { Entity = updated.Data, TenantId = tenantId, UserId = _currentUser.UserId }, cancellationToken);
        _logger.LogInformation("Policy {PolicyId} updated at scope {ScopeId} by {CallerId}", policyId, tenantId, _currentUser.UserId);
        return OperationResult<PolicyDetailDto>.Ok(existing.Data! with { Name = updated.Data.Name, Description = updated.Data.Description });
    }

    /// <inheritdoc />
    public async Task<OperationResult<PolicyDetailDto>> SetPermissionsAsync(
        Guid policyId,
        SetPolicyPermissionsDto request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var writable = await FindWritableDetailAsync(policyId, cancellationToken);
        if (!writable.Success)
        {
            return FailFrom<PolicyDetailDto, WritablePolicy>(writable);
        }

        var existing = OperationResult<PolicyDetailDto>.Ok(writable.Data!.Detail);

        var validation = await _setPermissionsValidator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
        {
            return OperationResult<PolicyDetailDto>.BadRequest(
                validation.Errors[0].ErrorMessage, validation.Errors.Select(e => e.ErrorMessage).ToList());
        }

        var permissions = await ResolveEntriesAsync(
            request.PermissionKeys, request.DeniedPermissionKeys, AllowsSystemOnly(writable.Data.Chain), cancellationToken);
        if (!permissions.Success)
        {
            return OperationResult<PolicyDetailDto>.Fail(permissions.Message, permissions.StatusCode, permissions.ErrorCode, permissions.Errors);
        }

        // Design §5.6: a System policy used by a role assigned below System cannot gain System-only keys
        var addsSystemOnly = permissions.Data!
            .Any(p => PermissionKeysAuth.SystemOnly.Contains(p.Key)
                && !writable.Data.Detail.Permissions.Any(e => e.Key == p.Key));
        if (addsSystemOnly && await _policyRepository.IsUsedBelowSystemAsync(policyId, cancellationToken))
        {
            return OperationResult<PolicyDetailDto>.BadRequest(
                "System-only permissions cannot be added to a policy that a role below System uses.");
        }

        // Escalation guard (GU-96, GU-103 D7): what can grant something new is checked. That is an
        // Allow the policy did not have, and a Deny that goes away (turned into an Allow, or removed).
        // Keeping a key, adding a Deny or removing an Allow only restricts.
        var current = existing.Data!.Permissions.ToDictionary(p => p.Key, p => p.Effect, StringComparer.Ordinal);
        var target = permissions.Data!.ToDictionary(p => p.Key, p => p.Effect, StringComparer.Ordinal);
        var newAllows = target
            .Where(t => t.Value == PermissionEffect.Allow && (!current.TryGetValue(t.Key, out var was) || was != PermissionEffect.Allow))
            .Select(t => t.Key);
        var liftedDenies = current
            .Where(c => c.Value == PermissionEffect.Deny && (!target.TryGetValue(c.Key, out var now) || now != PermissionEffect.Deny))
            .Select(c => c.Key);
        var held = await _holdGuard.CheckHoldsAsync(_currentUser.UserId, newAllows.Concat(liftedDenies).Distinct(StringComparer.Ordinal), cancellationToken);
        if (!held.Success)
        {
            return OperationResult<PolicyDetailDto>.Fail(held.Message, held.StatusCode, held.ErrorCode, held.Errors);
        }

        var tenantId = writable.Data.ScopeId;
        var replaced = await _policyRepository.ReplacePermissionsAsync(policyId, ToTarget(permissions.Data), cancellationToken);
        if (!replaced.Success || replaced.Data is null)
        {
            return OperationResult<PolicyDetailDto>.Fail(replaced.Message, replaced.StatusCode, replaced.ErrorCode);
        }

        if (replaced.Data.HasChanges)
        {
            _cacheVersions.Bump(tenantId);
            await PublishLinkEventsAsync(replaced.Data, tenantId, cancellationToken);
            _logger.LogInformation(
                "Permissions of policy {PolicyId} at scope {ScopeId} changed by {CallerId}: {Added} added, {Removed} removed, {Changed} changed effect",
                policyId, tenantId, _currentUser.UserId, replaced.Data.Added.Count, replaced.Data.Removed.Count, replaced.Data.Changed.Count);
        }

        return OperationResult<PolicyDetailDto>.Ok(existing.Data with { Permissions = permissions.Data });
    }

    /// <inheritdoc />
    public async Task<OperationResult> DeleteAsync(Guid policyId, CancellationToken cancellationToken = default)
    {
        var writable = await FindWritableDetailAsync(policyId, cancellationToken);
        if (!writable.Success)
        {
            return OperationResult.Fail(writable.Message, writable.StatusCode, writable.ErrorCode);
        }

        var policy = writable.Data!.Detail;
        if (policy.Roles.Count > 0)
        {
            return OperationResult.Fail(
                $"The policy '{policy.Name}' is used by roles and cannot be deleted. Detach it from them first.",
                409, AuthErrorCodes.PolicyInUse,
                policy.Roles.Select(r => $"Used by role '{r.Name}'.").ToList());
        }

        var deleted = await _policyRepository.DeleteAsync(policyId, cancellationToken);
        if (!deleted.Success)
        {
            return deleted.StatusCode == 409
                ? OperationResult.Fail(
                    $"A role was given the policy '{policy.Name}' while it was being deleted. Try again.",
                    409, AuthErrorCodes.PolicyInUse)
                : deleted;
        }

        var tenantId = writable.Data.ScopeId;
        _cacheVersions.Bump(tenantId);
        await PublishAsync(new EntityDeletedEvent<PolicyDto> { EntityId = policyId, TenantId = tenantId, UserId = _currentUser.UserId }, cancellationToken);
        _logger.LogInformation("Policy {PolicyId} deleted from scope {ScopeId} by {CallerId}", policyId, tenantId, _currentUser.UserId);
        return OperationResult.Ok();
    }

    // ── Helpers ───────────────────────────────────────────────────

    /// <summary>A policy the current scope may change, with the scope's chain and id.</summary>
    private sealed record WritablePolicy(ScopeChain Chain, Guid ScopeId, PolicyDetailDto Detail);

    /// <summary>The current scope's chain; 404 when there is no current scope (levels not synced) or it does not exist.</summary>
    private async Task<OperationResult<ScopeChain>> CurrentChainAsync(CancellationToken cancellationToken)
    {
        var scope = await _currentScope.GetAsync(cancellationToken);
        var chain = scope is { } s ? await _chains.GetChainAsync(s, cancellationToken) : null;
        return chain is null
            ? OperationResult<ScopeChain>.NotFound("Scope not found.")
            : OperationResult<ScopeChain>.Ok(chain);
    }

    /// <summary>System-only permissions belong in policies owned at System only (design §5.6).</summary>
    private static bool AllowsSystemOnly(ScopeChain chain) => chain.Scope.LevelKey == ScopeLevelKeys.System;

    /// <summary>
    /// A policy owned at the current scope. One visible here but owned above is 403: it is changed at
    /// its owner scope (Requirement 4.5); one not visible here is 404.
    /// </summary>
    private async Task<OperationResult<WritablePolicy>> FindWritableDetailAsync(Guid policyId, CancellationToken cancellationToken)
    {
        var chain = await CurrentChainAsync(cancellationToken);
        if (!chain.Success)
        {
            return OperationResult<WritablePolicy>.Fail(chain.Message, chain.StatusCode, chain.ErrorCode);
        }

        var scoped = await _policyRepository.GetAtAsync(policyId, chain.Data!, cancellationToken);
        if (!scoped.Success || scoped.Data is null)
        {
            return OperationResult<WritablePolicy>.NotFound("Policy not found.");
        }

        if (scoped.Data.IsInherited)
        {
            return OperationResult<WritablePolicy>.Forbidden(
                $"The policy '{scoped.Data.Name}' belongs to {scoped.Data.OwnerName}. Change it there.");
        }

        var detail = await _policyRepository.GetDetailAsync(policyId, cancellationToken);
        return detail is { Success: true, Data: not null }
            ? OperationResult<WritablePolicy>.Ok(new WritablePolicy(chain.Data!, chain.Data!.Scope.Scope.ScopeId, detail.Data))
            : OperationResult<WritablePolicy>.NotFound("Policy not found.");
    }

    /// <summary>
    /// The catalogue permissions for <paramref name="keys"/> (trimmed, duplicates ignored), or 400
    /// listing the unknown keys, and the system-only ones unless <paramref name="allowSystemOnly"/>.
    /// </summary>
    private async Task<OperationResult<List<PermissionDto>>> ResolveKeysAsync(IEnumerable<string>? keys, bool allowSystemOnly, CancellationToken cancellationToken)
    {
        var wanted = (keys ?? []).Select(k => k.Trim()).Distinct(StringComparer.Ordinal).ToList();
        if (wanted.Count == 0)
        {
            return OperationResult<List<PermissionDto>>.Ok([]);
        }

        var found = await _permissionRepository.GetByKeysAsync(wanted, cancellationToken);
        if (!found.Success || found.Data is null)
        {
            return OperationResult<List<PermissionDto>>.Fail(found.Message, found.StatusCode, found.ErrorCode);
        }

        var known = found.Data.Select(p => p.Key).ToHashSet(StringComparer.Ordinal);
        var errors = wanted
            .Where(k => !known.Contains(k))
            .Order(StringComparer.Ordinal)
            .Select(k => $"Unknown permission '{k}'.")
            .Concat(wanted
                .Where(k => !allowSystemOnly && known.Contains(k) && PermissionKeysAuth.SystemOnly.Contains(k))
                .Order(StringComparer.Ordinal)
                .Select(k => $"The permission '{k}' is reserved for the system and cannot be added to a policy."))
            .ToList();

        return errors.Count == 0
            ? OperationResult<List<PermissionDto>>.Ok(found.Data.OrderBy(p => p.Key, StringComparer.Ordinal).ToList())
            : OperationResult<List<PermissionDto>>.BadRequest(errors[0], errors);
    }

    /// <summary>
    /// The catalogue permissions for the allowed and the denied keys, each with its effect, sorted by
    /// key (GU-103). Unknown and system-only keys are refused in either list. The validator already
    /// refused a key given in both lists.
    /// </summary>
    private async Task<OperationResult<List<PolicyPermissionEntryDto>>> ResolveEntriesAsync(
        IEnumerable<string>? allowedKeys, IEnumerable<string>? deniedKeys, bool allowSystemOnly, CancellationToken cancellationToken)
    {
        var denied = (deniedKeys ?? []).Select(k => k.Trim()).ToHashSet(StringComparer.Ordinal);
        var resolved = await ResolveKeysAsync((allowedKeys ?? []).Concat(denied), allowSystemOnly, cancellationToken);
        if (!resolved.Success || resolved.Data is null)
        {
            return OperationResult<List<PolicyPermissionEntryDto>>.Fail(resolved.Message, resolved.StatusCode, resolved.ErrorCode, resolved.Errors);
        }

        return OperationResult<List<PolicyPermissionEntryDto>>.Ok(resolved.Data
            .Select(p => new PolicyPermissionEntryDto(
                p.Id, p.Key, p.Name, p.Description, p.Module,
                denied.Contains(p.Key) ? PermissionEffect.Deny : PermissionEffect.Allow))
            .ToList());
    }

    private static Dictionary<Guid, PermissionEffect> ToTarget(IEnumerable<PolicyPermissionEntryDto> entries)
        => entries.ToDictionary(e => e.Id, e => e.Effect);

    private async Task PublishLinkEventsAsync(PolicyPermissionChangesDto? changes, Guid tenantId, CancellationToken cancellationToken)
    {
        if (changes is null)
        {
            return;
        }

        foreach (var link in changes.Added)
        {
            await PublishAsync(new EntityCreatedEvent<PolicyPermissionDto> { Entity = link, TenantId = tenantId, UserId = _currentUser.UserId }, cancellationToken);
        }

        foreach (var link in changes.Removed)
        {
            await PublishAsync(new EntityDeletedEvent<PolicyPermissionDto> { EntityId = link.Id, TenantId = tenantId, UserId = _currentUser.UserId }, cancellationToken);
        }

        foreach (var link in changes.Changed)
        {
            await PublishAsync(new EntityUpdatedEvent<PolicyPermissionDto> { Entity = link, TenantId = tenantId, UserId = _currentUser.UserId }, cancellationToken);
        }
    }

    private Task PublishAsync<TEvent>(TEvent @event, CancellationToken cancellationToken)
        where TEvent : IEvent
        => SafeEventPublisher.PublishAsync(_eventBus, _logger, @event, cancellationToken);

    private static OperationResult NameTaken(string name)
        => OperationResult.Fail($"A policy named '{name}' already exists here.", 409, AuthErrorCodes.PolicyNameTaken);

    private static OperationResult<T> FailFrom<T>(OperationResult source)
        => OperationResult<T>.Fail(source.Message, source.StatusCode, source.ErrorCode, source.Errors);

    private static OperationResult<T> FailFrom<T, TSource>(OperationResult<TSource> source)
        => OperationResult<T>.Fail(source.Message, source.StatusCode, source.ErrorCode, source.Errors);

    private static string Trim(string? value) => (value ?? string.Empty).Trim();

    private static string? TrimToNull(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    /// <summary>Stops the transaction with a business result; it rolls back.</summary>
    private sealed class AbortException(OperationResult result) : Exception(result.Message)
    {
        public OperationResult Result { get; } = result;
    }
}
