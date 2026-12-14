namespace GroundUp.Auth.Core.Dtos;

/// <summary>
/// A scope's implicit role as the API shows it (GU-116): every member of the parent scope holds the
/// role at the scope.
/// </summary>
/// <param name="RoleId">The role.</param>
/// <param name="RoleName">The role's name.</param>
/// <param name="OwnerLevelKey">The level of the scope that owns the role.</param>
/// <param name="OwnerScopeId">The scope that owns the role.</param>
/// <param name="OwnerName">The owner scope's name.</param>
/// <param name="ParentLevelKey">The parent scope's level.</param>
/// <param name="ParentScopeId">The parent scope, whose members hold the role.</param>
/// <param name="ParentName">The parent scope's name.</param>
public sealed record ImplicitRoleDto(
    Guid RoleId,
    string RoleName,
    string OwnerLevelKey,
    Guid OwnerScopeId,
    string OwnerName,
    string ParentLevelKey,
    Guid ParentScopeId,
    string ParentName);
