using GroundUp.Auth.Core.Enums;

namespace GroundUp.Auth.Core.Dtos;

/// <summary>
/// One grant behind a permission's outcome (GU-103): a role the user holds in a tenant and, unless
/// it is a Tenant Admin source, the policy that allows or denies the permission.
/// </summary>
/// <param name="TenantId">The tenant the role is held in.</param>
/// <param name="TenantName">The tenant's name.</param>
/// <param name="RoleId">The role.</param>
/// <param name="RoleName">The role's name.</param>
/// <param name="PolicyId">The policy, or null for a Tenant Admin source.</param>
/// <param name="PolicyName">The policy's name, or null.</param>
/// <param name="Effect">The policy's effect, or null for a Tenant Admin source.</param>
/// <param name="Applies">
/// False for a Deny that does not count because the user is Tenant Admin in its tenant (shown so the
/// outcome can be understood).
/// </param>
public sealed record PermissionSourceDto(
    Guid TenantId,
    string TenantName,
    Guid RoleId,
    string RoleName,
    Guid? PolicyId,
    string? PolicyName,
    PermissionEffect? Effect,
    bool Applies);
