namespace GroundUp.Auth.Core.Dtos;

/// <summary>
/// A user's permissions in the current tenant (GU-96), as returned by <c>/auth/me</c>.
/// </summary>
/// <param name="AllPermissions">
/// True for a System Admin, and for a Tenant Admin of the current tenant: they pass every permission
/// check. <paramref name="Permissions"/> is then empty.
/// </param>
/// <param name="Permissions">The permission keys the user holds in the current tenant, sorted. Denied keys are left out.</param>
/// <param name="DeniedPermissions">The keys explicitly denied to the user in the current tenant, sorted (GU-103). Empty when not given.</param>
public sealed record PermissionSummaryDto(bool AllPermissions, List<string> Permissions, List<string>? DeniedPermissions = null)
{
    /// <summary>The keys explicitly denied to the user in the current tenant, sorted (GU-103).</summary>
    public List<string> DeniedPermissions { get; init; } = DeniedPermissions ?? [];
}
