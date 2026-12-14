using GroundUp.Auth.Core;
using GroundUp.Auth.Core.Dtos;
using GroundUp.Auth.Core.Enums;
using GroundUp.Auth.Data.Abstractions;
using GroundUp.Auth.Services.Events;
using GroundUp.Auth.Services.Roles;
using GroundUp.Core.Abstractions;
using GroundUp.Core.Results;
using GroundUp.Core.Scopes;
using GroundUp.Events;
using Microsoft.Extensions.Logging;

namespace GroundUp.Auth.Services.Scopes;

/// <summary>Default <see cref="IScopeAccessService"/> (GU-116 design §2).</summary>
internal sealed class ScopeAccessService : IScopeAccessService
{
    private readonly ICurrentUser _currentUser;
    private readonly IScopeLevelRegistry _levels;
    private readonly IScopeChainService _chains;
    private readonly IRoleRepository _roles;
    private readonly IScopeImplicitRoleRepository _implicitRoles;
    private readonly RoleGrantPolicy _grantPolicy;
    private readonly PermissionCacheVersions _cacheVersions;
    private readonly ScopeEntryRule _entryRule;
    private readonly ILogger<ScopeAccessService> _logger;
    private readonly IEventBus? _eventBus;

    public ScopeAccessService(
        ICurrentUser currentUser,
        IScopeLevelRegistry levels,
        IScopeChainService chains,
        IRoleRepository roles,
        IScopeImplicitRoleRepository implicitRoles,
        IMembershipRepository memberships,
        IPermissionService permissions,
        RoleGrantPolicy grantPolicy,
        PermissionCacheVersions cacheVersions,
        ILogger<ScopeAccessService> logger,
        IEventBus? eventBus = null)
    {
        _currentUser = currentUser;
        _levels = levels;
        _chains = chains;
        _roles = roles;
        _implicitRoles = implicitRoles;
        _grantPolicy = grantPolicy;
        _cacheVersions = cacheVersions;
        _logger = logger;
        _eventBus = eventBus;
        _entryRule = new ScopeEntryRule(permissions, memberships);
    }

    /// <inheritdoc />
    public async Task<OperationResult<ImplicitRoleDto?>> GetImplicitRoleAsync(
        string levelKey, Guid scopeId, CancellationToken cancellationToken = default)
    {
        var target = await ResolveAsync(levelKey, scopeId, cancellationToken);
        if (!target.Success || target.Data is null)
        {
            return target.AsFailure<ImplicitRoleDto?>();
        }

        var chain = target.Data;
        var row = await _implicitRoles.GetAsync(chain.Scope.Scope, cancellationToken);
        return OperationResult<ImplicitRoleDto?>.Ok(row is null ? null : await ToDtoAsync(row.RoleId, chain, cancellationToken));
    }

    /// <inheritdoc />
    public async Task<OperationResult<ImplicitRoleDto?>> SetImplicitRoleAsync(
        string levelKey, Guid scopeId, Guid? roleId, CancellationToken cancellationToken = default)
    {
        var target = await ResolveAsync(levelKey, scopeId, cancellationToken);
        if (!target.Success || target.Data is null)
        {
            return target.AsFailure<ImplicitRoleDto?>();
        }

        var chain = target.Data;

        // [S, P, ..., System]: P must exist and must not be System
        if (chain.Nodes.Count < 3)
        {
            return OperationResult<ImplicitRoleDto?>.Fail(
                "Only a scope under an organization (or deeper) can give the members of its parent a role.",
                400, AuthErrorCodes.ScopeHasNoParent);
        }

        var scope = chain.Scope.Scope;
        var current = await _implicitRoles.GetAsync(scope, cancellationToken);
        if (roleId is not { } newRoleId)
        {
            return await ClearAsync(chain, current, cancellationToken);
        }

        if (current?.RoleId == newRoleId)
        {
            return OperationResult<ImplicitRoleDto?>.Ok(await ToDtoAsync(newRoleId, chain, cancellationToken));
        }

        var role = await _roles.GetAtAsync(newRoleId, chain, cancellationToken);
        if (role is not { Success: true, Data: { } scoped })
        {
            return OperationResult<ImplicitRoleDto?>.NotFound("Role not found.");
        }

        if (scoped.IsBuiltIn)
        {
            return OperationResult<ImplicitRoleDto?>.Fail(
                $"The built-in role '{scoped.Name}' cannot be given to every member of the parent scope.",
                400, AuthErrorCodes.RoleIsBuiltIn);
        }

        if (scoped.AssignableLevelKey != chain.Scope.LevelKey)
        {
            return OperationResult<ImplicitRoleDto?>.Fail(
                $"The role '{scoped.Name}' is assigned at the {scoped.AssignableLevelKey} level, not here.",
                400, AuthErrorCodes.RoleNotAssignableHere);
        }

        // Giving the role to everyone needs the right to grant it at the scope; replacing a role, the
        // right to remove that one too
        var grant = await CheckRightAsync(newRoleId, chain, RoleChange.Assign, cancellationToken);
        if (!grant.Success)
        {
            return grant.AsFailure<ImplicitRoleDto?>();
        }

        if (current is not null)
        {
            var remove = await CheckRightAsync(current.RoleId, chain, RoleChange.Remove, cancellationToken);
            if (!remove.Success)
            {
                return remove.AsFailure<ImplicitRoleDto?>();
            }
        }

        var parent = chain.Nodes[1].Scope;
        var saved = await _implicitRoles.SetAsync(
            new ScopeImplicitRoleDto(scope.LevelId, scope.ScopeId, parent.LevelId, parent.ScopeId, newRoleId), cancellationToken);
        if (!saved.Success)
        {
            return saved.AsFailure<ImplicitRoleDto?>();
        }

        _cacheVersions.Bump(scope.ScopeId);
        _logger.LogInformation(
            "Implicit role of scope {ScopeId} set to {RoleId} (was {PreviousRoleId})", scope.ScopeId, newRoleId, current?.RoleId);
        await SafeEventPublisher.PublishAsync(_eventBus, _logger, new ImplicitRoleSet
        {
            LevelId = scope.LevelId,
            ScopeId = scope.ScopeId,
            RoleId = newRoleId,
            PreviousRoleId = current?.RoleId,
            TenantId = chain.OwningTenant?.Scope.ScopeId,
            UserId = _currentUser.UserId
        }, cancellationToken);
        return OperationResult<ImplicitRoleDto?>.Ok(await ToDtoAsync(newRoleId, chain, cancellationToken));
    }

    private async Task<OperationResult<ImplicitRoleDto?>> ClearAsync(
        ScopeChain chain, ScopeImplicitRoleDto? current, CancellationToken cancellationToken)
    {
        if (current is null)
        {
            return OperationResult<ImplicitRoleDto?>.Ok(null);
        }

        var remove = await CheckRightAsync(current.RoleId, chain, RoleChange.Remove, cancellationToken);
        if (!remove.Success)
        {
            return remove.AsFailure<ImplicitRoleDto?>();
        }

        var scope = chain.Scope.Scope;
        await _implicitRoles.ClearAsync(scope, cancellationToken);
        _cacheVersions.Bump(scope.ScopeId);
        _logger.LogInformation("Implicit role {RoleId} of scope {ScopeId} cleared", current.RoleId, scope.ScopeId);
        await SafeEventPublisher.PublishAsync(_eventBus, _logger, new ImplicitRoleCleared
        {
            LevelId = scope.LevelId,
            ScopeId = scope.ScopeId,
            PreviousRoleId = current.RoleId,
            TenantId = chain.OwningTenant?.Scope.ScopeId,
            UserId = _currentUser.UserId
        }, cancellationToken);
        return OperationResult<ImplicitRoleDto?>.Ok(null);
    }

    /// <summary>
    /// The scope's chain, when it exists and the caller may enter it: 401 without a user, else 404 for
    /// both an unknown scope and one the caller may not enter, so neither is revealed.
    /// </summary>
    private async Task<OperationResult<ScopeChain>> ResolveAsync(string levelKey, Guid scopeId, CancellationToken cancellationToken)
    {
        var userId = _currentUser.UserId;
        if (userId == Guid.Empty)
        {
            return OperationResult<ScopeChain>.Unauthorized();
        }

        var level = string.IsNullOrWhiteSpace(levelKey) ? null : await _levels.GetAsync(levelKey.Trim(), cancellationToken);
        var chain = level is null || scopeId == Guid.Empty
            ? null
            : await _chains.GetChainAsync(new ScopeRef(level.Id, scopeId), cancellationToken);
        if (chain is null || !await _entryRule.CanEnterAsync(userId, chain, cancellationToken))
        {
            return OperationResult<ScopeChain>.Fail("Scope not found.", 404, AuthErrorCodes.ScopeNotFound);
        }

        return OperationResult<ScopeChain>.Ok(chain);
    }

    /// <summary>
    /// Whether the caller may grant (or remove) the role for everyone at the scope: the grant rules
    /// with no known recipient (<see cref="RoleGrantPolicy"/>).
    /// </summary>
    private async Task<OperationResult> CheckRightAsync(Guid roleId, ScopeChain chain, RoleChange change, CancellationToken cancellationToken)
    {
        var role = await _roles.GetAtAsync(roleId, chain, cancellationToken);
        if (role is not { Success: true, Data: { } scoped })
        {
            // The role the scope has is always visible there; a missing one cannot be checked
            return OperationResult.Forbidden("You do not have permission to change the access of this scope.");
        }

        var dto = new RoleDto(scoped.Id, scoped.Name, scoped.Description, scoped.RoleType, chain.Scope.Scope.ScopeId, scoped.IsBuiltIn);
        return await _grantPolicy.CheckAsync(
            _currentUser.UserId, Guid.Empty, dto, chain.Scope.Scope, change, RoleAssignmentSource.Manual, cancellationToken);
    }

    private async Task<ImplicitRoleDto?> ToDtoAsync(Guid roleId, ScopeChain chain, CancellationToken cancellationToken)
    {
        var role = await _roles.GetAtAsync(roleId, chain, cancellationToken);
        if (role is not { Success: true, Data: { } scoped })
        {
            return null;
        }

        var parent = chain.Nodes[1];
        return new ImplicitRoleDto(
            scoped.Id, scoped.Name, scoped.OwnerLevelKey, scoped.OwnerScopeId, scoped.OwnerName,
            parent.LevelKey, parent.Scope.ScopeId, parent.Name);
    }
}
