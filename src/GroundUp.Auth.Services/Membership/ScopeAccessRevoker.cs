using GroundUp.Auth.Core.Abstractions;
using GroundUp.Auth.Core.Dtos;
using GroundUp.Events;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;

namespace GroundUp.Auth.Services.Membership;

/// <summary>
/// Ends a user's current access to a scope after a change that takes rights away (leaving, being
/// removed, losing a role): publishes a role-removed event per removed assignment, records a token
/// revocation cutoff (GU-71) and evicts cached permissions. Run only after the change is saved.
/// <para>
/// GU-105: was <c>TenantAccessRevoker</c>. Tokens are revoked per tenant (<c>tid</c>), so the cutoff
/// ends the sessions of a tenant; for a scope that is not a tenant it matches no token, and the
/// user's permission cache version alone makes the next check read the database.
/// </para>
/// </summary>
public sealed class ScopeAccessRevoker
{
    private readonly ITokenRevocationStore _revocationStore;
    private readonly IMemoryCache _cache;
    private readonly IEventBus? _eventBus;
    private readonly ILogger<ScopeAccessRevoker> _logger;
    private readonly PermissionCacheVersions? _versions;

    /// <summary>
    /// Initializes a new instance of <see cref="ScopeAccessRevoker"/>.
    /// </summary>
    /// <param name="revocationStore">Records token revocation cutoffs.</param>
    /// <param name="cache">The cache holding resolved permissions.</param>
    /// <param name="logger">Logger.</param>
    /// <param name="eventBus">
    /// The event bus, when the application registered one (<c>AddGroundUpEvents</c>). Without it no events
    /// are published; cached permissions are still evicted directly.
    /// </param>
    /// <param name="versions">
    /// The permission cache versions (registered by <c>AddGroundUpAuth</c>). Bumping the user's version
    /// also makes the entries of the tenants below this one stale (GU-103). Optional for tests.
    /// </param>
    public ScopeAccessRevoker(
        ITokenRevocationStore revocationStore,
        IMemoryCache cache,
        ILogger<ScopeAccessRevoker> logger,
        IEventBus? eventBus = null,
        PermissionCacheVersions? versions = null)
    {
        _revocationStore = revocationStore;
        _cache = cache;
        _eventBus = eventBus;
        _logger = logger;
        _versions = versions;
    }

    /// <summary>
    /// Publishes <see cref="EntityDeletedEvent{T}"/> for each removed assignment, records the
    /// revocation cutoff and evicts cached permissions. Failures of the store or of event handlers are
    /// logged and do not undo the change: it is already saved, and the token stops working within its
    /// lifetime.
    /// </summary>
    /// <param name="userId">The user whose access ends.</param>
    /// <param name="scopeId">The scope (a tenant's id ends the sessions of that tenant).</param>
    /// <param name="removedRoles">The assignments that were removed, if any.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    public async Task EndAccessAsync(
        Guid userId,
        Guid scopeId,
        IReadOnlyList<UserRoleDto>? removedRoles = null,
        CancellationToken cancellationToken = default)
    {
        foreach (var row in removedRoles ?? [])
        {
            await PublishSafelyAsync(new EntityDeletedEvent<UserRoleDto>
            {
                EntityId = row.Id,
                // The affected user and tenant, which the permission-cache handler reads
                TenantId = scopeId,
                UserId = userId
            }, cancellationToken);
        }

        try
        {
            await _revocationStore.RevokeTenantAccessAsync(userId, scopeId, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex,
                "Could not record token revocation for user {UserId} in scope {ScopeId}; existing tokens stay valid until they expire",
                userId, scopeId);
        }

        EvictPermissions(userId, scopeId);
    }

    /// <summary>
    /// Evicts the user's cached permissions for the tenant, and makes every other entry of the user
    /// stale (the hierarchy entries of tenants below this one included), so the next check reads the
    /// database.
    /// </summary>
    public void EvictPermissions(Guid userId, Guid tenantId)
    {
        _cache.Remove(PermissionCacheKeys.For(userId, tenantId));
        _versions?.BumpUser(userId);
    }

    /// <summary>
    /// Publishes an event after a saved change; a handler failure is logged and does not change the
    /// outcome (as in <c>BaseService</c>).
    /// </summary>
    internal async Task PublishSafelyAsync<TEvent>(TEvent @event, CancellationToken cancellationToken)
        where TEvent : IEvent
    {
        if (_eventBus is null)
        {
            return;
        }

        try
        {
            await _eventBus.PublishAsync(@event, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "Publishing {EventType} failed; the change is saved", typeof(TEvent).Name);
        }
    }
}
