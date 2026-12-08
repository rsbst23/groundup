using GroundUp.Auth.Core.Enums;

namespace GroundUp.Auth.Core.Dtos;

/// <summary>
/// Input DTO for creating a new role.
/// </summary>
/// <param name="Name">The role name.</param>
/// <param name="Description">The role's description.</param>
/// <param name="RoleType">
/// Application (the default when omitted) or Workspace. The roles API refuses System (GU-95).
/// </param>
/// <param name="AssignableLevelKey">
/// The level the role is assigned at (GU-105): the current scope's level when omitted, or a level
/// below it (a tenant's role for its workspaces, for example).
/// </param>
public record CreateRoleDto(
    string Name,
    string? Description,
    RoleType RoleType = RoleType.Application,
    string? AssignableLevelKey = null);
