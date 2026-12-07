namespace GroundUp.Auth.Core.Dtos;

/// <summary>
/// A policy of the current tenant in a list (GU-96).
/// </summary>
/// <param name="Id">The policy id.</param>
/// <param name="Name">The policy name, unique in the tenant ignoring case.</param>
/// <param name="Description">An optional description.</param>
/// <param name="PermissionKeys">The keys the policy allows, sorted.</param>
/// <param name="RoleCount">How many roles of the tenant use the policy.</param>
/// <param name="DeniedPermissionKeys">The keys the policy denies, sorted (GU-103).</param>
/// <param name="OwnerLevelKey">The level of the scope that owns the policy (GU-105); null when not known.</param>
/// <param name="OwnerScopeId">The scope that owns the policy; null when not known.</param>
/// <param name="OwnerName">The owner scope's display name; null when not known.</param>
/// <param name="IsInherited">True when the policy is owned above the current scope: read-only here (GU-105 Requirement 4.5).</param>
public sealed record TenantPolicyDto(
    Guid Id,
    string Name,
    string? Description,
    List<string> PermissionKeys,
    int RoleCount,
    List<string> DeniedPermissionKeys,
    string? OwnerLevelKey = null,
    Guid? OwnerScopeId = null,
    string? OwnerName = null,
    bool IsInherited = false)
{
    /// <summary>Builds the DTO from a policy as seen at a scope (GU-105).</summary>
    /// <param name="policy">The policy at the scope.</param>
    public static TenantPolicyDto From(ScopedPolicyDto policy)
        => new(policy.Id, policy.Name, policy.Description, policy.PermissionKeys.ToList(), policy.RoleCount, policy.DeniedKeys.ToList(),
            policy.OwnerLevelKey, policy.OwnerScopeId, policy.OwnerName, policy.IsInherited);
}
