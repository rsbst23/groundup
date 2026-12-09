namespace GroundUp.Auth.Core.Dtos;

/// <summary>
/// What happened to one person of a bulk add (GU-105 task 13). A person who was added but could not be
/// given the role has <see cref="Added"/> true, <see cref="RoleGiven"/> false and the role's error.
/// </summary>
/// <param name="UserId">The user.</param>
/// <param name="Added">Whether they are now a member (added, reactivated, or already one).</param>
/// <param name="RoleGiven">Whether the role was given; null when no role was asked for or they were not added.</param>
/// <param name="ErrorCode">The error code of the step that failed, or null.</param>
/// <param name="Message">Why it failed, or null.</param>
public sealed record AddMemberOutcomeDto(Guid UserId, bool Added, bool? RoleGiven, string? ErrorCode, string? Message);
