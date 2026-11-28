namespace GroundUp.Auth.Services;

/// <summary>
/// The one place that builds the cache key for a user's resolved permissions in a tenant.
/// Used by <see cref="PermissionService"/> (which caches) and by every component that evicts,
/// so the formats cannot drift apart.
/// </summary>
public static class PermissionCacheKeys
{
    /// <summary>
    /// Returns the permission cache key for <paramref name="userId"/> in <paramref name="tenantId"/>.
    /// </summary>
    /// <param name="userId">The user.</param>
    /// <param name="tenantId">The tenant (<see cref="Guid.Empty"/> for no tenant).</param>
    /// <returns>The cache key.</returns>
    public static string For(Guid userId, Guid tenantId) => $"permissions:{userId}:{tenantId}";

    /// <summary>
    /// Returns the key for <paramref name="userId"/>'s permissions over <paramref name="tenantId"/>
    /// and its parents (the hierarchy check, GU-103).
    /// </summary>
    /// <param name="userId">The user.</param>
    /// <param name="tenantId">The tenant the check is for.</param>
    /// <returns>The cache key.</returns>
    public static string ForChain(Guid userId, Guid tenantId) => $"permissions:chain:{userId}:{tenantId}";

    /// <summary>
    /// Returns the key for a tenant's chain of parents (GU-103). The chain never changes once the
    /// tenant exists, so it does not depend on any version.
    /// </summary>
    /// <param name="tenantId">The tenant.</param>
    /// <returns>The cache key.</returns>
    public static string TenantChain(Guid tenantId) => $"tenant-chain:{tenantId}";
}
