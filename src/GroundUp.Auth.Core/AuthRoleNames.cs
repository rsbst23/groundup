using GroundUp.Core.Scopes;

namespace GroundUp.Auth.Core;

/// <summary>
/// Names of the built-in level Admin roles (GU-105 design §4.2). There is one per level, owned at
/// System and seeded by <c>LevelAdminSeeder</c>, named <c>{Level.Name} Admin</c>. The names are for
/// people: code finds a built-in Admin by <c>IsBuiltIn</c> and its assignable level, never by name.
/// </summary>
public static class AuthRoleNames
{
    /// <summary>
    /// The System scope's id (<see cref="ScopeIds.System"/>). Before GU-105 this was the id of a seeded
    /// System tenant row. That row is gone, but System-level memberships and assignments use this id
    /// as their scope, so code that compares a role's or assignment's tenant against it still works
    /// until the services move off the tenant bridge (GU-105 tasks 8 and 9).
    /// </summary>
    public static readonly Guid SystemTenantId = ScopeIds.System;

    /// <summary>
    /// The System level's built-in Admin: allowed everything at every scope (D18).
    /// </summary>
    public const string SystemAdmin = "System Admin";

    /// <summary>
    /// The Tenant level's built-in Admin: full access within the tenant where it is assigned and the
    /// tenants below it.
    /// </summary>
    public const string TenantAdmin = "Tenant Admin";

    /// <summary>
    /// The name of a level's built-in Admin: <c>{levelName} Admin</c> ("System Admin", "Tenant Admin",
    /// "Workspace Admin").
    /// </summary>
    /// <param name="levelName">The level's display name.</param>
    public static string AdminOf(string levelName) => $"{levelName} Admin";
}
