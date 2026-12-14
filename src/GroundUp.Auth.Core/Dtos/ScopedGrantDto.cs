using GroundUp.Auth.Core.Enums;

namespace GroundUp.Auth.Core.Dtos;

/// <summary>
/// One row behind a permission check at a scope (GU-105): an assignment at a scope, its role, and one
/// of the role's policy permissions. A role with no policies (a built-in Admin) yields one row with no
/// policy and no key.
/// </summary>
/// <param name="LevelId">The assignment's level.</param>
/// <param name="ScopeId">The assignment's scope.</param>
/// <param name="RoleId">The role.</param>
/// <param name="RoleName">The role's name.</param>
/// <param name="IsBuiltIn">The role is a built-in level Admin.</param>
/// <param name="AssignableLevelId">The level the role is assignable at.</param>
/// <param name="PolicyId">The policy, if any.</param>
/// <param name="PolicyName">The policy's name, if any.</param>
/// <param name="PermissionKey">The permission key, if any.</param>
/// <param name="Effect">Allow or Deny, if any.</param>
/// <param name="ImplicitFromScopeId">
/// For a grant through the scope's implicit role (GU-116), the parent scope whose members hold it; null
/// for an explicit assignment.
/// </param>
public sealed record ScopedGrantDto(
    Guid LevelId,
    Guid ScopeId,
    Guid RoleId,
    string RoleName,
    bool IsBuiltIn,
    Guid AssignableLevelId,
    Guid? PolicyId,
    string? PolicyName,
    string? PermissionKey,
    PermissionEffect? Effect,
    Guid? ImplicitFromScopeId = null);
