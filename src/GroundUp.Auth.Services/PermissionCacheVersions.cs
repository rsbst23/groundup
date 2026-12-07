using System.Collections.Concurrent;

namespace GroundUp.Auth.Services;

/// <summary>
/// A version number per scope for cached permission sets (GU-96, GU-105 design §5.5). A change that
/// can alter what many users hold (a policy's permissions, a role's policies, a policy delete) bumps
/// the version of the role's or policy's owner scope. <see cref="PermissionService"/> stores the
/// versions of every scope in the checked scope's chain and reloads an entry when any has moved on,
/// so every user at that scope or below gets the change on their next request, without evicting them
/// one by one.
/// <para>
/// Registered as a singleton by <c>AddGroundUpAuth</c>. Like the cache it versions, it is per process:
/// other instances see the change when their cached sets expire (until a distributed cache, GU-47).
/// </para>
/// </summary>
public sealed class PermissionCacheVersions
{
    private readonly ConcurrentDictionary<Guid, long> _versions = new();
    private readonly ConcurrentDictionary<Guid, long> _userVersions = new();

    /// <summary>
    /// The scope's current version (0 until the first bump).
    /// </summary>
    /// <param name="scopeId">The scope (a tenant id, a workspace id, or the System scope id).</param>
    public long Current(Guid scopeId) => _versions.TryGetValue(scopeId, out var version) ? version : 0;

    /// <summary>
    /// Makes every cached permission set at the scope and below it stale. Call after the change is saved.
    /// </summary>
    /// <param name="scopeId">The owner scope of the role or policy that changed.</param>
    /// <returns>The new version.</returns>
    public long Bump(Guid scopeId) => _versions.AddOrUpdate(scopeId, 1, (_, version) => version + 1);

    /// <summary>
    /// The user's current version (0 until the first bump), GU-103.
    /// </summary>
    /// <param name="userId">The user.</param>
    public long CurrentUser(Guid userId) => _userVersions.TryGetValue(userId, out var version) ? version : 0;

    /// <summary>
    /// Makes every cached permission entry of the user stale, at every scope (GU-103). Call after a
    /// change to the user's roles or memberships is saved: a role removed in a parent tenant must also
    /// reach the entries of the scopes below it.
    /// </summary>
    /// <param name="userId">The user whose roles or memberships changed.</param>
    /// <returns>The new version.</returns>
    public long BumpUser(Guid userId) => _userVersions.AddOrUpdate(userId, 1, (_, version) => version + 1);
}
