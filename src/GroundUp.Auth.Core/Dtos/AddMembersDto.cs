namespace GroundUp.Auth.Core.Dtos;

/// <summary>
/// Adds several existing users as members of the current scope, optionally giving each a role there
/// (GU-105 task 13, <c>POST /api/members/bulk</c>).
/// </summary>
/// <param name="UserIds">The users; 1 to 100, repeats ignored.</param>
/// <param name="RoleId">A role to give each person added, or null.</param>
public sealed record AddMembersDto(IReadOnlyList<Guid> UserIds, Guid? RoleId = null);
