namespace GroundUp.Auth.Core.Dtos;

/// <summary>
/// The body of <c>PUT /api/scopes/{levelKey}/{scopeId}/implicit-role</c> (GU-116).
/// </summary>
/// <param name="RoleId">The role the parent scope's members hold at the scope; null for none.</param>
public sealed record SetImplicitRoleDto(Guid? RoleId);
