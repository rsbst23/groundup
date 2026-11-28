using GroundUp.Auth.Core.Dtos;
using GroundUp.Events;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;

namespace GroundUp.Auth.Services.EventHandlers;

/// <summary>
/// Handles cache invalidation when user-role assignments are created or deleted.
/// Evicts the permission cache entry for the affected user and tenant, and bumps the user's cache
/// version (GU-103) so the hierarchy entries of the tenants below are stale too, so that subsequent
/// permission checks reflect the updated role assignments.
/// </summary>
public sealed class UserRoleChangedHandler :
    IEventHandler<EntityCreatedEvent<UserRoleDto>>,
    IEventHandler<EntityDeletedEvent<UserRoleDto>>
{
    private readonly IMemoryCache _cache;
    private readonly ILogger<UserRoleChangedHandler> _logger;
    private readonly PermissionCacheVersions? _versions;

    /// <summary>
    /// Initializes a new instance of the <see cref="UserRoleChangedHandler"/> class.
    /// </summary>
    /// <param name="cache">The in-memory cache storing permission sets.</param>
    /// <param name="logger">Logger for diagnostic output.</param>
    /// <param name="versions">The permission cache versions (registered by <c>AddGroundUpAuth</c>); optional for tests.</param>
    public UserRoleChangedHandler(IMemoryCache cache, ILogger<UserRoleChangedHandler> logger, PermissionCacheVersions? versions = null)
    {
        _cache = cache;
        _logger = logger;
        _versions = versions;
    }

    /// <summary>
    /// Handles a user-role creation event by evicting the affected user's permission cache entry.
    /// </summary>
    /// <param name="event">The entity created event containing the new user-role assignment.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    public Task HandleAsync(EntityCreatedEvent<UserRoleDto> @event, CancellationToken cancellationToken = default)
    {
        var dto = @event.Entity;
        Evict(dto.UserId, dto.TenantId, "creation");
        return Task.CompletedTask;
    }

    /// <summary>
    /// Handles a user-role deletion event by evicting the affected user's permission cache entry.
    /// Uses the UserId and TenantId from the base event metadata populated by the publishing service.
    /// </summary>
    /// <param name="event">The entity deleted event for the removed user-role assignment.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    public Task HandleAsync(EntityDeletedEvent<UserRoleDto> @event, CancellationToken cancellationToken = default)
    {
        if (@event.UserId is null || @event.TenantId is null)
        {
            _logger.LogWarning(
                "Cannot evict permission cache for deleted UserRole {EntityId}: UserId or TenantId not available in event metadata",
                @event.EntityId);
            return Task.CompletedTask;
        }

        Evict(@event.UserId.Value, @event.TenantId.Value, "deletion");
        return Task.CompletedTask;
    }

    private void Evict(Guid userId, Guid tenantId, string change)
    {
        var cacheKey = PermissionCacheKeys.For(userId, tenantId);
        _cache.Remove(cacheKey);
        _versions?.BumpUser(userId);
        _logger.LogDebug("Evicted permission cache for key {CacheKey} due to UserRole {Change}", cacheKey, change);
    }
}
