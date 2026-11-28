using GroundUp.Auth.Core.Dtos;

namespace GroundUp.Auth.Services;

/// <summary>
/// A user's effective permissions for a tenant, for explanations (GU-103).
/// </summary>
/// <param name="IsSuperAdmin">True when the user is SuperAdmin (allowed everything; no grants are read).</param>
/// <param name="Chain">The tenant and its parents. Incomplete or empty chains give no permissions.</param>
/// <param name="Permissions">The effective permissions over the chain.</param>
public sealed record EffectivePermissionsReport(bool IsSuperAdmin, TenantChainDto Chain, EffectivePermissions Permissions);
