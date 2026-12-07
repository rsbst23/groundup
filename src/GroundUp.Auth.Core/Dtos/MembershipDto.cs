using GroundUp.Auth.Core.Enums;

namespace GroundUp.Auth.Core.Dtos;

/// <summary>
/// A user's membership at one scope (GU-105).
/// </summary>
/// <param name="Id">The membership id.</param>
/// <param name="UserId">The user.</param>
/// <param name="LevelId">The scope's level.</param>
/// <param name="ScopeId">The scope.</param>
/// <param name="ParentMembershipId">The user's membership at the parent scope; null directly under System.</param>
/// <param name="ExternalUserId">The identity provider id for this membership (Tenant-level memberships only).</param>
/// <param name="Status">Active, Inactive or Pending.</param>
public record MembershipDto(
    Guid Id,
    Guid UserId,
    Guid LevelId,
    Guid ScopeId,
    Guid? ParentMembershipId,
    string? ExternalUserId,
    MembershipStatus Status)
{
    /// <summary>True when the membership is Active.</summary>
    public bool IsActive => Status == MembershipStatus.Active;
}
