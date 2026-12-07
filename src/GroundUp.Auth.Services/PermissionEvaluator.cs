using GroundUp.Auth.Core.Dtos;
using GroundUp.Auth.Core.Enums;

namespace GroundUp.Auth.Services;

/// <summary>
/// The permission rule (GU-103, GU-105), as in AWS IAM: an explicit Deny wins over any Allow, and
/// without an Allow a key is not held. Pure, so permission checks and explanations use the same rule.
/// <list type="bullet">
///   <item>A scope where the user holds a built-in Admin role (<see cref="ScopedGrantDto.IsBuiltIn"/>,
///   never found by name) allows every key.</item>
///   <item>A Deny applies unless it comes from a scope where the user is an Admin: an Admin could remove
///   it there anyway. So a Deny in a child tenant restricts a parent tenant's Admin, and a Deny in a
///   parent restricts a child's Admin.</item>
///   <item>System Admin is not handled here: callers allow it before evaluating (D18).</item>
/// </list>
/// </summary>
public static class PermissionEvaluator
{
    /// <summary>
    /// Works out the effective permissions from the user's grants at the counted scopes (the grants
    /// already belong to those scopes only).
    /// </summary>
    /// <param name="grants">The grants, as read by <c>IUserRoleRepository.GetScopedGrantsAsync</c>.</param>
    public static EffectivePermissions Evaluate(IReadOnlyList<ScopedGrantDto> grants)
    {
        ArgumentNullException.ThrowIfNull(grants);

        var adminScopes = grants
            .Where(g => g.IsBuiltIn)
            .Select(g => g.ScopeId)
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
                if (!adminScopes.Contains(grant.ScopeId))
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
        return new EffectivePermissions(adminScopes.Count > 0, allowed, denied, adminScopes, grants);
    }
}
