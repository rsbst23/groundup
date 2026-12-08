namespace GroundUp.Auth.Core.Dtos;

/// <summary>Adds an existing user as a member of the current scope (GU-105, <c>POST /api/members</c>).</summary>
/// <param name="UserId">The user; an Active member of the scope above.</param>
public sealed record AddMemberDto(Guid UserId);
