namespace GroundUp.Auth.Core.Dtos;

/// <summary>
/// A scope's implicit role as stored (GU-116): the members of the parent scope hold the role at the scope.
/// </summary>
/// <param name="LevelId">The scope's level.</param>
/// <param name="ScopeId">The scope.</param>
/// <param name="ParentLevelId">The parent scope's level.</param>
/// <param name="ParentScopeId">The parent scope.</param>
/// <param name="RoleId">The role.</param>
public sealed record ScopeImplicitRoleDto(Guid LevelId, Guid ScopeId, Guid ParentLevelId, Guid ParentScopeId, Guid RoleId);
