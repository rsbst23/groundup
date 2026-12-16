namespace GroundUp.Auth.Core;

/// <summary>
/// Well-known permission keys for the GroundUp auth module.
/// These are seeded on startup by <c>DefaultPermissionSeeder</c> and can be
/// referenced in <c>[RequiresPermission]</c> attributes or service-layer checks.
/// <para>
/// Convention: <c>{module}.{resource}.{action}</c> (dot-notation).
/// Actions: <c>read</c> (view), <c>write</c> (create + update), <c>delete</c> (remove).
/// </para>
/// </summary>
public static class PermissionKeysAuth
{
    // --- Users ---
    public const string UsersRead = "auth.users.read";
    public const string UsersWrite = "auth.users.write";
    public const string UsersDelete = "auth.users.delete";

    // --- Tenants ---
    public const string TenantsRead = "auth.tenants.read";
    public const string TenantsWrite = "auth.tenants.write";
    public const string TenantsDelete = "auth.tenants.delete";

    // --- Roles ---
    public const string RolesRead = "auth.roles.read";
    public const string RolesWrite = "auth.roles.write";
    public const string RolesDelete = "auth.roles.delete";
    public const string RolesAssignSystem = "auth.roles.assign-system";

    /// <summary>
    /// Assign and remove roles other than System Admin and Tenant Admin in the current tenant (GU-68).
    /// System Admin can only be granted by a System Admin, and Tenant Admin only by a Tenant Admin of that
    /// tenant or a System Admin, whatever permissions the caller holds.
    /// </summary>
    public const string RolesAssign = "auth.roles.assign";

    // --- Members, invitations, join links (GU-68) ---

    /// <summary>List the tenant's members and their roles.</summary>
    public const string MembersRead = "auth.members.read";

    /// <summary>Remove members from the tenant.</summary>
    public const string MembersManage = "auth.members.manage";

    /// <summary>Create, list, resend and revoke invitations.</summary>
    public const string InvitationsSend = "auth.invitations.send";

    /// <summary>Create, list, regenerate and revoke join links.</summary>
    public const string JoinLinksManage = "auth.joinlinks.manage";

    // --- Scopes (GU-105) ---

    /// <summary>
    /// Use the management rights held at a scope in the scopes below it too. Where a level does not
    /// inherit roles (a team under a tenant), a right held above, such as <see cref="RolesAssign"/>
    /// or <see cref="MembersManage"/>, counts below only together with this key at the same scope.
    /// Built-in Admins hold every key, so an Admin above can always manage the scopes below.
    /// </summary>
    public const string ScopesManageBelow = "auth.scopes.manage-below";

    // --- Permissions ---
    public const string PermissionsRead = "auth.permissions.read";
    public const string PermissionsWrite = "auth.permissions.write";

    // --- Settings ---
    public const string SettingsRead = "settings.read";
    public const string SettingsManage = "settings.manage";

    /// <summary>
    /// Read settings in every scope below the one where it is held, and see those scopes in the
    /// settings tree (GU-91). Does not count at that scope itself: <see cref="SettingsRead"/> does.
    /// </summary>
    public const string SettingsReadBelow = "settings.read-below";

    /// <summary>
    /// Change settings in every scope below the one where it is held (GU-91). Implies
    /// <see cref="SettingsReadBelow"/>. Does not count at that scope itself: <see cref="SettingsManage"/> does.
    /// </summary>
    public const string SettingsManageBelow = "settings.manage-below";

    // --- Keys of GU-118 (one per operation, never implied). The old keys above stay until the switch
    // (task 4 of phase-10q), then they are removed; the definitions are in AuthPermissionDefinitions
    // and SettingsPermissionDefinitions. ---

    /// <summary>Create a role (<c>auth.roles.create</c>).</summary>
    public const string RolesCreate = "auth.roles.create";

    /// <summary>Change a role's name and description, and set or clear the default role (<c>auth.roles.update</c>).</summary>
    public const string RolesUpdate = "auth.roles.update";

    /// <summary>Attach a policy to a role (<c>auth.role-policies.create</c>).</summary>
    public const string RolePoliciesCreate = "auth.role-policies.create";

    /// <summary>Detach a policy from a role (<c>auth.role-policies.delete</c>).</summary>
    public const string RolePoliciesDelete = "auth.role-policies.delete";

    /// <summary>Remove a member from a scope (<c>auth.members.delete</c>).</summary>
    public const string MembersDelete = "auth.members.delete";

    /// <summary>List invitations (<c>auth.invitations.read</c>).</summary>
    public const string InvitationsRead = "auth.invitations.read";

    /// <summary>Send an invitation (<c>auth.invitations.create</c>).</summary>
    public const string InvitationsCreate = "auth.invitations.create";

    /// <summary>Resend an invitation (<c>auth.invitations.update</c>).</summary>
    public const string InvitationsUpdate = "auth.invitations.update";

    /// <summary>Withdraw an invitation (<c>auth.invitations.revoke</c>).</summary>
    public const string InvitationsRevoke = "auth.invitations.revoke";

    /// <summary>List join links (<c>auth.joinlinks.read</c>).</summary>
    public const string JoinLinksRead = "auth.joinlinks.read";

    /// <summary>Create a join link (<c>auth.joinlinks.create</c>).</summary>
    public const string JoinLinksCreate = "auth.joinlinks.create";

    /// <summary>Regenerate a join link (<c>auth.joinlinks.update</c>).</summary>
    public const string JoinLinksUpdate = "auth.joinlinks.update";

    /// <summary>Withdraw a join link (<c>auth.joinlinks.revoke</c>).</summary>
    public const string JoinLinksRevoke = "auth.joinlinks.revoke";

    /// <summary>Let a management right count in the scopes below (<c>auth.scopes.delegate</c>).</summary>
    public const string ScopesDelegate = "auth.scopes.delegate";

    /// <summary>List and open policies (<c>auth.policies.read</c>).</summary>
    public const string PoliciesRead = "auth.policies.read";

    /// <summary>Create a policy (<c>auth.policies.create</c>).</summary>
    public const string PoliciesCreate = "auth.policies.create";

    /// <summary>Rename a policy and change its permissions (<c>auth.policies.update</c>).</summary>
    public const string PoliciesUpdate = "auth.policies.update";

    /// <summary>Delete a policy (<c>auth.policies.delete</c>).</summary>
    public const string PoliciesDelete = "auth.policies.delete";

    /// <summary>Set a setting value (<c>settings.update</c>).</summary>
    public const string SettingsUpdate = GroundUp.Core.Constants.SettingsPermissionKeys.Update;

    /// <summary>Clear a setting value (<c>settings.delete</c>).</summary>
    public const string SettingsDelete = GroundUp.Core.Constants.SettingsPermissionKeys.Delete;

    /// <summary>Read settings in the scopes below (<c>settings.below.read</c>).</summary>
    public const string SettingsBelowRead = GroundUp.Core.Constants.SettingsPermissionKeys.BelowRead;

    /// <summary>Set settings in the scopes below (<c>settings.below.update</c>).</summary>
    public const string SettingsBelowUpdate = GroundUp.Core.Constants.SettingsPermissionKeys.BelowUpdate;

    /// <summary>Clear settings in the scopes below (<c>settings.below.delete</c>).</summary>
    public const string SettingsBelowDelete = GroundUp.Core.Constants.SettingsPermissionKeys.BelowDelete;

    /// <summary>
    /// Keys that only the system (System Admin) may hold (GU-96). They are not listed in a tenant's
    /// permission catalogue and cannot be added to a tenant policy.
    /// </summary>
    public static readonly IReadOnlySet<string> SystemOnly = new HashSet<string>(StringComparer.Ordinal)
    {
        RolesAssignSystem,
        TenantsWrite,
        TenantsDelete
    };

    /// <summary>
    /// Keys that were renamed, old to new. The permission seeder renames the stored permission in
    /// place so the policies that hold it keep it (GU-105: <c>settings.manage.tenant</c> became
    /// <see cref="SettingsManage"/>, one key for every level).
    /// </summary>
    public static readonly IReadOnlyList<(string OldKey, string NewKey)> RenamedKeys =
    [
        ("settings.manage.tenant", SettingsManage)
    ];

    /// <summary>
    /// All built-in permission definitions with metadata for seeding.
    /// Each tuple is (Key, Name, Description, Module).
    /// </summary>
    public static readonly IReadOnlyList<(string Key, string Name, string Description, string Module)> All = new[]
    {
        (UsersRead, "Read Users", "View user accounts and profiles", "auth"),
        (UsersWrite, "Write Users", "Create and update user accounts", "auth"),
        (UsersDelete, "Delete Users", "Deactivate or remove user accounts", "auth"),

        (TenantsRead, "Read Tenants", "View tenant information", "auth"),
        (TenantsWrite, "Write Tenants", "Create and update tenants", "auth"),
        (TenantsDelete, "Delete Tenants", "Deactivate or remove tenants", "auth"),

        (RolesRead, "Read Roles", "View roles and their policy assignments", "auth"),
        (RolesWrite, "Write Roles", "Create and update roles and policy assignments", "auth"),
        (RolesDelete, "Delete Roles", "Remove roles", "auth"),
        (RolesAssignSystem, "Assign System Roles", "Assign or revoke system-level roles (e.g., System Admin). Only System Admins should hold this permission.", "auth"),
        (RolesAssign, "Assign Roles", "Assign and remove roles other than the built-in Admins (System Admin, Tenant Admin)", "auth"),
        (MembersRead, "Read Members", "List the organization's members and their roles", "auth"),
        (MembersManage, "Manage Members", "Remove members from the organization", "auth"),
        (InvitationsSend, "Send Invitations", "Create, list, resend and revoke invitations", "auth"),
        (JoinLinksManage, "Manage Join Links", "Create, list, regenerate and revoke join links", "auth"),
        (ScopesManageBelow, "Manage Scopes Below", "Use this role's management rights (assigning roles, managing members) in the scopes below too", "auth"),

        (PermissionsRead, "Read Permissions", "View permission definitions", "auth"),
        (PermissionsWrite, "Write Permissions", "Create, change and delete policies and the permissions they grant", "auth"),

        (SettingsRead, "Read Settings", "View settings, their definitions and effective values (secret values stay masked)", "settings"),
        (SettingsManage, "Manage Settings", "Create, change and delete setting values at a scope", "settings"),
        (SettingsReadBelow, "Read Settings Below", "Read settings in every scope below this one, and see those scopes in the settings tree", "settings"),
        (SettingsManageBelow, "Manage Settings Below", "Change settings in every scope below this one", "settings"),
    };
}
