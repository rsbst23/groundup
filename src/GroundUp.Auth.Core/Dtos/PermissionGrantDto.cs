using GroundUp.Auth.Core.Enums;

namespace GroundUp.Auth.Core.Dtos;

/// <summary>
/// One row of a user's grants (GU-103): a role the user holds in a tenant, and one permission of
/// one of its policies with the policy's effect. A role without policies, or a policy without
/// permissions, gives a row whose later fields are null, so the role itself is still visible
/// (for example to see that the user is TenantAdmin there).
/// </summary>
/// <param name="TenantId">The tenant the role is held in.</param>
/// <param name="RoleId">The role.</param>
/// <param name="RoleName">The role's name.</param>
/// <param name="PolicyId">The policy, or null for a role without policies.</param>
/// <param name="PolicyName">The policy's name, or null.</param>
/// <param name="PermissionKey">The permission key, or null for a role or policy without permissions.</param>
/// <param name="Effect">The policy's effect on the permission, or null with no permission.</param>
public sealed record PermissionGrantDto(
    Guid TenantId,
    Guid RoleId,
    string RoleName,
    Guid? PolicyId,
    string? PolicyName,
    string? PermissionKey,
    PermissionEffect? Effect);
