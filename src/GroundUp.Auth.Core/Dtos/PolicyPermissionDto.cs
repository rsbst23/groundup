using GroundUp.Auth.Core.Enums;

namespace GroundUp.Auth.Core.Dtos;

/// <summary>
/// Read-only representation of a policy-permission assignment for API responses and event payloads.
/// </summary>
/// <param name="Id">The unique identifier of the policy-permission record.</param>
/// <param name="PolicyId">The policy identifier.</param>
/// <param name="PermissionId">The permission identifier.</param>
/// <param name="Effect">Whether the policy allows or denies the permission (GU-103).</param>
public record PolicyPermissionDto(
    Guid Id,
    Guid PolicyId,
    Guid PermissionId,
    PermissionEffect Effect = PermissionEffect.Allow);
