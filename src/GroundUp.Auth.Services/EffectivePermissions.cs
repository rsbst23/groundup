using GroundUp.Auth.Core.Dtos;
using GroundUp.Auth.Core.Enums;

namespace GroundUp.Auth.Services;

/// <summary>
/// What a user may do at a scope (GU-103, GU-105), as worked out by
/// <see cref="PermissionEvaluator.Evaluate"/> from their grants at the scope's counted scopes.
/// </summary>
/// <param name="AllowAll">True when the user holds a built-in Admin role at a counted scope: every key is allowed unless denied.</param>
/// <param name="Allowed">Keys allowed by a policy and not denied.</param>
/// <param name="Denied">Keys denied by a policy at a scope where the user is not an Admin. These are refused, even with <paramref name="AllowAll"/>.</param>
/// <param name="AdminScopeIds">The counted scopes where the user holds a built-in Admin role.</param>
/// <param name="Grants">The grants the answer was worked out from (for explanations).</param>
public sealed record EffectivePermissions(
    bool AllowAll,
    IReadOnlySet<string> Allowed,
    IReadOnlySet<string> Denied,
    IReadOnlySet<Guid> AdminScopeIds,
    IReadOnlyList<ScopedGrantDto> Grants)
{
    /// <summary>No grants: nothing allowed.</summary>
    public static EffectivePermissions None { get; } = new(
        false,
        new HashSet<string>(StringComparer.Ordinal),
        new HashSet<string>(StringComparer.Ordinal),
        new HashSet<Guid>(),
        []);

    /// <summary>
    /// Whether the key is held: not denied, and allowed by a policy or by an Admin role.
    /// </summary>
    /// <param name="permissionKey">The permission key.</param>
    public bool Holds(string permissionKey)
        => Decide(permissionKey) == EffectiveDecision.Allowed;

    /// <summary>
    /// The decision for the key: denied by a policy, else allowed by a policy or an Admin role, else
    /// not granted (GU-91).
    /// </summary>
    /// <param name="permissionKey">The permission key.</param>
    public EffectiveDecision Decide(string permissionKey)
        => Denied.Contains(permissionKey)
            ? EffectiveDecision.Denied
            : AllowAll || Allowed.Contains(permissionKey) ? EffectiveDecision.Allowed : EffectiveDecision.NotGranted;
}
