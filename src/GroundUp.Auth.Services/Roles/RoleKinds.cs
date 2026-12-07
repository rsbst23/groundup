using GroundUp.Auth.Core.Dtos;
using GroundUp.Auth.Core.Enums;

namespace GroundUp.Auth.Services.Roles;

/// <summary>
/// The three kinds of role that the grant rules distinguish (GU-68 Requirement 1, GU-105 design §5.3).
/// </summary>
internal enum RoleKind
{
    /// <summary>The System level's built-in Admin (System Admin).</summary>
    SystemAdmin,

    /// <summary>The built-in Admin of another level (Tenant Admin).</summary>
    LevelAdmin,

    /// <summary>Any other role, defined by the application or a tenant.</summary>
    Other
}

/// <summary>
/// Classifies roles from existing data, by flag, never by name.
/// </summary>
internal static class RoleKinds
{
    /// <summary>
    /// Built-in roles (<c>IsSystem</c>, the tenant bridge's form of <c>IsBuiltIn</c>) are the level
    /// Admins: the System one has <see cref="RoleType.System"/> (its assignable level is System), the
    /// others are level Admins. Everything else, including a tenant's own role named like an Admin, is
    /// Other.
    /// </summary>
    public static RoleKind Classify(RoleDto role)
    {
        if (!role.IsSystem)
        {
            return RoleKind.Other;
        }

        return role.RoleType == RoleType.System ? RoleKind.SystemAdmin : RoleKind.LevelAdmin;
    }

    /// <summary>
    /// As <see cref="Classify(RoleDto)"/>, from the scoped form (design §5.3): a built-in role
    /// assignable at System is the System Admin, any other built-in role a level Admin.
    /// </summary>
    public static RoleKind Classify(ScopedRoleDto role)
    {
        if (!role.IsBuiltIn)
        {
            return RoleKind.Other;
        }

        return role.AssignableLevelKey == GroundUp.Core.Scopes.ScopeLevelKeys.System ? RoleKind.SystemAdmin : RoleKind.LevelAdmin;
    }
}
