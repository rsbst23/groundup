using GroundUp.Auth.Core.Dtos;

namespace GroundUp.Auth.Services;

/// <summary>
/// What a user may do over a chain of tenants (GU-103), as worked out by
/// <see cref="PermissionEvaluator.Evaluate"/> from their grants. For the current tenant the chain is
/// that tenant alone.
/// </summary>
/// <param name="AllowAll">True when the user is TenantAdmin in a tenant of the chain: every key is allowed unless denied.</param>
/// <param name="Allowed">Keys allowed by a policy and not denied.</param>
/// <param name="Denied">Keys denied by a policy in a tenant where the user is not TenantAdmin. These are refused, even with <paramref name="AllowAll"/>.</param>
/// <param name="AdminTenantIds">The tenants of the chain where the user is TenantAdmin.</param>
/// <param name="Grants">The grants the answer was worked out from (for explanations).</param>
public sealed record EffectivePermissions(
    bool AllowAll,
    IReadOnlySet<string> Allowed,
    IReadOnlySet<string> Denied,
    IReadOnlySet<Guid> AdminTenantIds,
    IReadOnlyList<PermissionGrantDto> Grants)
{
    /// <summary>No grants: nothing allowed.</summary>
    public static EffectivePermissions None { get; } = new(
        false,
        new HashSet<string>(StringComparer.Ordinal),
        new HashSet<string>(StringComparer.Ordinal),
        new HashSet<Guid>(),
        []);

    /// <summary>
    /// Whether the key is held: not denied, and allowed by a policy or by TenantAdmin.
    /// </summary>
    /// <param name="permissionKey">The permission key.</param>
    public bool Holds(string permissionKey)
        => !Denied.Contains(permissionKey) && (AllowAll || Allowed.Contains(permissionKey));
}
