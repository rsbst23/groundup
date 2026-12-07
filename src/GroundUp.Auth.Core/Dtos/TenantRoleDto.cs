using GroundUp.Auth.Core.Enums;

namespace GroundUp.Auth.Core.Dtos;

/// <summary>
/// A role of the current tenant as the roles API returns it (GU-95): the fields of
/// <see cref="RoleDto"/> plus whether it is the tenant's default role for new members.
/// </summary>
/// <param name="Id">The role id.</param>
/// <param name="Name">The role name, unique in the tenant ignoring case.</param>
/// <param name="Description">An optional description.</param>
/// <param name="RoleType">Application or Workspace (System only for the System Admin role, which is not listed).</param>
/// <param name="TenantId">The tenant the role belongs to.</param>
/// <param name="IsSystem">True for a built-in role (Tenant Admin), which cannot be renamed or deleted.</param>
/// <param name="IsDefault">True when new members of the tenant get this role.</param>
/// <param name="PolicyCount">How many policies are attached to the role (GU-97); 0 for Tenant Admin, which needs none.</param>
/// <param name="ActiveMemberCount">The distinct active members holding the role (GU-97d).</param>
/// <param name="PendingMemberCount">The distinct pending members holding the role: open invitations to it (GU-97d).</param>
/// <param name="OwnerLevelKey">The level of the scope that owns the role (GU-105), for example <c>system</c> or <c>tenant</c>; null when not known.</param>
/// <param name="OwnerScopeId">The scope that owns the role; null when not known.</param>
/// <param name="OwnerName">The owner scope's display name; null when not known.</param>
/// <param name="IsInherited">True when the role is owned above the current scope: read-only here (GU-105 Requirement 4.5).</param>
/// <param name="AssignableLevelKey">The level the role is assigned at; null when not known.</param>
public sealed record TenantRoleDto(
    Guid Id,
    string Name,
    string? Description,
    RoleType RoleType,
    Guid TenantId,
    bool IsSystem,
    bool IsDefault,
    int PolicyCount = 0,
    int ActiveMemberCount = 0,
    int PendingMemberCount = 0,
    string? OwnerLevelKey = null,
    Guid? OwnerScopeId = null,
    string? OwnerName = null,
    bool IsInherited = false,
    string? AssignableLevelKey = null)
{
    /// <summary>
    /// Builds the DTO from a role as seen at a scope (GU-105). <c>TenantId</c> keeps its meaning for
    /// clients written before GU-105: the current scope for a built-in Admin, else the owner scope.
    /// </summary>
    /// <param name="role">The role at the scope.</param>
    /// <param name="currentScopeId">The current scope.</param>
    public static TenantRoleDto From(ScopedRoleDto role, Guid currentScopeId)
        => new(role.Id, role.Name, role.Description, role.RoleType,
            role.IsBuiltIn ? currentScopeId : role.OwnerScopeId,
            role.IsBuiltIn, role.IsDefault, role.PolicyCount, role.ActiveMemberCount, role.PendingMemberCount,
            role.OwnerLevelKey, role.OwnerScopeId, role.OwnerName, role.IsInherited, role.AssignableLevelKey);

    /// <summary>
    /// Builds the DTO from a <see cref="RoleDto"/>.
    /// </summary>
    /// <param name="role">The role.</param>
    /// <param name="isDefault">Whether it is the tenant's default role.</param>
    /// <param name="counts">The role's policy and member counts; zero when null.</param>
    public static TenantRoleDto From(RoleDto role, bool isDefault, RoleCountsDto? counts = null)
        => new(role.Id, role.Name, role.Description, role.RoleType, role.TenantId, role.IsSystem, isDefault,
            counts?.PolicyCount ?? 0, counts?.ActiveMemberCount ?? 0, counts?.PendingMemberCount ?? 0);
}
