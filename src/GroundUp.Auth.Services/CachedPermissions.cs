namespace GroundUp.Auth.Services;

/// <summary>
/// A user's effective permissions over a chain of tenants, as cached by <see cref="PermissionService"/>
/// (the current tenant under <see cref="PermissionCacheKeys.For"/>, a tenant's chain under
/// <see cref="PermissionCacheKeys.ForChain"/>), with the <see cref="PermissionCacheVersions"/> read
/// before loading (GU-96, GU-103). An entry is reloaded when the user's version or the version of
/// any tenant of the chain has moved on.
/// </summary>
/// <param name="UserVersion">The user's version when loading started.</param>
/// <param name="TenantVersions">Each chain tenant's version when loading started, in chain order.</param>
/// <param name="Permissions">The effective permissions.</param>
public sealed record CachedPermissions(long UserVersion, IReadOnlyList<long> TenantVersions, EffectivePermissions Permissions);
