namespace GroundUp.Auth.Core.Dtos;

/// <summary>
/// A person the caller may add as a member of the current scope (GU-105 task 13,
/// <c>GET /api/members/candidates</c>), with the nearest scope above where they are a member.
/// </summary>
/// <param name="UserId">The user.</param>
/// <param name="Email">Email address.</param>
/// <param name="DisplayName">Display name.</param>
/// <param name="MemberOfLevelKey">The level of the nearest scope above where they are a member.</param>
/// <param name="MemberOfScopeId">That scope.</param>
/// <param name="MemberOfName">Its display name.</param>
public sealed record AddableMemberDto(
    Guid UserId,
    string Email,
    string DisplayName,
    string MemberOfLevelKey,
    Guid MemberOfScopeId,
    string MemberOfName);
