namespace GroundUp.Auth.Services;

/// <summary>
/// The one place that builds the cache key for a user's resolved permissions at a scope.
/// Used by <see cref="PermissionService"/> (which caches) and by every component that evicts,
/// so the formats cannot drift apart.
/// </summary>
public static class PermissionCacheKeys
{
    /// <summary>
    /// Returns the permission cache key for <paramref name="userId"/> at <paramref name="scopeId"/>
    /// (GU-105 design §5.5). Scope ids are unique across levels, so the level is not part of the key.
    /// </summary>
    /// <param name="userId">The user.</param>
    /// <param name="scopeId">The scope the check is at (a tenant id, a workspace id, or the System scope id).</param>
    /// <returns>The cache key.</returns>
    public static string For(Guid userId, Guid scopeId) => $"permissions:{userId}:{scopeId}";
}
