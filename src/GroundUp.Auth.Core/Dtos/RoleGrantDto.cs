using GroundUp.Auth.Core.Enums;

namespace GroundUp.Auth.Core.Dtos;

/// <summary>
/// One permission a role's policy allows or denies (GU-96, GU-103). A role has one row per
/// permission and policy.
/// </summary>
/// <param name="PermissionKey">The permission key.</param>
/// <param name="PolicyId">The policy.</param>
/// <param name="PolicyName">The policy's name.</param>
/// <param name="Effect">Whether the policy allows or denies the permission.</param>
public sealed record RoleGrantDto(string PermissionKey, Guid PolicyId, string PolicyName, PermissionEffect Effect = PermissionEffect.Allow);
