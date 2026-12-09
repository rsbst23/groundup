namespace GroundUp.Auth.Core.Dtos;

/// <summary>
/// A person who could be added at a scope, as the membership repository finds them (GU-105 task 13):
/// an Active member of at least one of the scopes asked about, not yet a member at the target.
/// </summary>
/// <param name="UserId">The user.</param>
/// <param name="Email">Email address.</param>
/// <param name="DisplayName">Display name.</param>
/// <param name="MemberOfScopeIds">The scopes asked about where the person is an Active member.</param>
public sealed record MemberCandidateDto(Guid UserId, string Email, string DisplayName, IReadOnlyList<Guid> MemberOfScopeIds);
