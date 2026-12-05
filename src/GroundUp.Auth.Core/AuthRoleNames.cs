using GroundUp.Core.Scopes;

namespace GroundUp.Auth.Core;

/// <summary>
/// Names of the built-in level Admin roles (GU-105). There is one per level, owned at System and
/// seeded by <c>LevelAdminSeeder</c>. Until task 7.4 of GU-105 (which identifies them by flag and
/// level, and renames them "System Admin" and "Tenant Admin"), the System and Tenant ones keep
/// their earlier names.
/// </summary>
public static class AuthRoleNames
{
    /// <summary>
    /// The System scope's id (<see cref="ScopeIds.System"/>). Before GU-105 this was the id of a seeded
    /// System tenant row. That row is gone, but System-level memberships and assignments use this id
    /// as their scope, so code that compares a role's or assignment's tenant against it still works
    /// until task 6.
    /// </summary>
    public static readonly Guid SystemTenantId = ScopeIds.System;

    /// <summary>
    /// The System level's built-in Admin: full system access. Bypasses all permission checks.
    /// </summary>
    public const string SuperAdmin = "SuperAdmin";

    /// <summary>
    /// The Tenant level's built-in Admin: full access within the tenant where it is assigned.
    /// </summary>
    public const string TenantAdmin = "TenantAdmin";

    /// <summary>
    /// The name of a level's built-in Admin: <c>{levelName} Admin</c>, with the System and Tenant
    /// levels' names kept as <see cref="SuperAdmin"/> and <see cref="TenantAdmin"/> for now.
    /// </summary>
    /// <param name="levelKey">The level key.</param>
    /// <param name="levelName">The level's display name.</param>
    public static string AdminOf(string levelKey, string levelName) => levelKey switch
    {
        ScopeLevelKeys.System => SuperAdmin,
        ScopeLevelKeys.Tenant => TenantAdmin,
        _ => $"{levelName} Admin"
    };
}
