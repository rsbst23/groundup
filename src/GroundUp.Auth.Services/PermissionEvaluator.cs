using GroundUp.Auth.Core;
using GroundUp.Auth.Core.Dtos;
using GroundUp.Auth.Core.Enums;

namespace GroundUp.Auth.Services;

/// <summary>
/// The permission rule (GU-103), as in AWS IAM: an explicit Deny wins over any Allow, and without an
/// Allow a key is not held. Pure, so permission checks and explanations use the same rule.
/// <list type="bullet">
///   <item>A tenant where the user holds the role named TenantAdmin allows every key.</item>
///   <item>A Deny applies unless it comes from a tenant where the user is TenantAdmin: a TenantAdmin
///   could remove it there anyway. So a Deny in a child tenant restricts a parent tenant's admin, and a
///   Deny in a parent restricts a child's admin.</item>
///   <item>SuperAdmin is not handled here: callers allow it before evaluating.</item>
/// </list>
/// </summary>
public static class PermissionEvaluator
{
    /// <summary>
    /// Works out the effective permissions from the user's grants over a chain of tenants (the grants
    /// already belong to the chain's tenants only).
    /// </summary>
    /// <param name="grants">The grants, as read by <c>IUserRoleRepository.GetGrantsAsync</c>.</param>
    public static EffectivePermissions Evaluate(IReadOnlyList<PermissionGrantDto> grants)
    {
        ArgumentNullException.ThrowIfNull(grants);

        var adminTenants = grants
            .Where(g => string.Equals(g.RoleName, AuthRoleNames.TenantAdmin, StringComparison.OrdinalIgnoreCase))
            .Select(g => g.TenantId)
            .ToHashSet();

        var allowed = new HashSet<string>(StringComparer.Ordinal);
        var denied = new HashSet<string>(StringComparer.Ordinal);
        foreach (var grant in grants)
        {
            if (grant.PermissionKey is null)
            {
                continue;
            }

            if (grant.Effect == PermissionEffect.Deny)
            {
                if (!adminTenants.Contains(grant.TenantId))
                {
                    denied.Add(grant.PermissionKey);
                }
            }
            else if (grant.Effect == PermissionEffect.Allow)
            {
                allowed.Add(grant.PermissionKey);
            }
        }

        allowed.ExceptWith(denied);
        return new EffectivePermissions(adminTenants.Count > 0, allowed, denied, adminTenants, grants);
    }
}
