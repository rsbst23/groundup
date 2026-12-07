namespace GroundUp.Auth.Services;

/// <summary>
/// A user's effective permissions at a scope, as cached by <see cref="PermissionService"/> under
/// <see cref="PermissionCacheKeys.For"/>, with the <see cref="PermissionCacheVersions"/> read before
/// loading (GU-96, GU-105 design §5.5). An entry is reloaded when the user's version or the version of
/// any scope of the full chain has moved on. The full chain, not only the counted scopes: a role
/// assigned at a workspace may be owned at System, and a change there must reach the workspace entry.
/// </summary>
/// <param name="UserVersion">The user's version when loading started.</param>
/// <param name="ScopeVersions">Each chain scope's version when loading started, in chain order.</param>
/// <param name="Permissions">The effective permissions.</param>
public sealed record CachedPermissions(long UserVersion, IReadOnlyList<long> ScopeVersions, EffectivePermissions Permissions);
