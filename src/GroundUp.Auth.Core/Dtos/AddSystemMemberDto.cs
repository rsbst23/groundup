namespace GroundUp.Auth.Core.Dtos;

/// <summary>Adds a System member by email (GU-105, <c>POST /api/system/members</c>).</summary>
/// <param name="Email">The email of a user who has signed in at least once.</param>
public sealed record AddSystemMemberDto(string Email);
