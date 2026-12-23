using GroundUp.Core.Constants;

namespace GroundUp.Auth.Core;

/// <summary>
/// The permission keys of the GroundUp auth module, for <c>[RequiresPermission]</c> attributes and
/// service-layer checks (GU-118). The convention is <see cref="Permissions.PermissionConvention"/>:
/// <c>{module}.{resource}.{operation}</c>, discrete operations (<c>read</c>, <c>create</c>, <c>update</c>,
/// <c>delete</c>, and the verbs <c>assign</c>, <c>delegate</c>, <c>revoke</c>), and no key implies another.
/// <para>
/// The definitions (name, description, translator note, access level, related permissions) are in
/// <see cref="Permissions.AuthPermissionDefinitions"/> and <see cref="Permissions.SettingsPermissionDefinitions"/>;
/// <c>DefaultPermissionSeeder</c> writes them to the database on startup.
/// </para>
/// </summary>
public static class PermissionKeysAuth
{
    // --- Roles ---

    /// <summary>List and open roles (<c>auth.roles.read</c>).</summary>
    public const string RolesRead = "auth.roles.read";

    /// <summary>Create a role (<c>auth.roles.create</c>).</summary>
    public const string RolesCreate = "auth.roles.create";

    /// <summary>Change a role's name and description, and set or clear the default role (<c>auth.roles.update</c>).</summary>
    public const string RolesUpdate = "auth.roles.update";

    /// <summary>Delete a role that is not in use (<c>auth.roles.delete</c>).</summary>
    public const string RolesDelete = "auth.roles.delete";

    /// <summary>
    /// Assign and remove roles other than System Admin and Tenant Admin in the current scope (GU-68).
    /// System Admin can only be granted by a System Admin, and Tenant Admin only by a Tenant Admin of that
    /// tenant or a System Admin, whatever permissions the caller holds (<c>auth.roles.assign</c>).
    /// </summary>
    public const string RolesAssign = "auth.roles.assign";

    /// <summary>Attach a policy to a role (<c>auth.role-policies.create</c>).</summary>
    public const string RolePoliciesCreate = "auth.role-policies.create";

    /// <summary>Detach a policy from a role (<c>auth.role-policies.delete</c>).</summary>
    public const string RolePoliciesDelete = "auth.role-policies.delete";

    // --- Members, invitations, join links (GU-68) ---

    /// <summary>List the scope's members and their roles (<c>auth.members.read</c>).</summary>
    public const string MembersRead = "auth.members.read";

    /// <summary>Add a person to the scope, with an optional role (<c>auth.members.create</c>).</summary>
    public const string MembersCreate = "auth.members.create";

    /// <summary>Remove a member from the scope (<c>auth.members.delete</c>).</summary>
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

    // --- Scopes (GU-105) ---

    /// <summary>
    /// Use the management rights held at a scope in the scopes below it too. Where a level does not
    /// inherit roles (a team under a tenant), a right held above, such as <see cref="RolesAssign"/>
    /// or <see cref="MembersDelete"/>, counts below only together with this key at the same scope.
    /// Built-in Admins hold every key, so an Admin above can always manage the scopes below
    /// (<c>auth.scopes.delegate</c>).
    /// </summary>
    public const string ScopesDelegate = "auth.scopes.delegate";

    // --- Policies and the permission catalogue ---

    /// <summary>List and open policies (<c>auth.policies.read</c>).</summary>
    public const string PoliciesRead = "auth.policies.read";

    /// <summary>Create a policy (<c>auth.policies.create</c>).</summary>
    public const string PoliciesCreate = "auth.policies.create";

    /// <summary>Rename a policy and change its permissions (<c>auth.policies.update</c>).</summary>
    public const string PoliciesUpdate = "auth.policies.update";

    /// <summary>Delete a policy that no role uses (<c>auth.policies.delete</c>).</summary>
    public const string PoliciesDelete = "auth.policies.delete";

    /// <summary>Browse the catalogue of permissions (<c>auth.permissions.read</c>).</summary>
    public const string PermissionsRead = "auth.permissions.read";

    // --- Sign-in of an enterprise organization (GU-69 part 2) ---
    /// <summary>See who may join the enterprise organization at their first sign-in and its company sign-in (<c>auth.sign-in.read</c>).</summary>
    public const string SignInRead = "auth.sign-in.read";
    /// <summary>Change who may join the enterprise organization and its company sign-in (<c>auth.sign-in.update</c>).</summary>
    public const string SignInUpdate = "auth.sign-in.update";

    // --- Settings (the strings are shared with the settings services, which cannot reference this project) ---

    /// <summary>Read settings at the scope the caller is in (<c>settings.read</c>).</summary>
    public const string SettingsRead = SettingsPermissionKeys.Read;

    /// <summary>Set a setting value (<c>settings.update</c>).</summary>
    public const string SettingsUpdate = SettingsPermissionKeys.Update;

    /// <summary>Clear a setting value (<c>settings.delete</c>).</summary>
    public const string SettingsDelete = SettingsPermissionKeys.Delete;

    /// <summary>
    /// Read settings in every scope below the one where it is held, and see those scopes in the settings
    /// tree (GU-91). Does not count at that scope itself: <see cref="SettingsRead"/> does
    /// (<c>settings.below.read</c>).
    /// </summary>
    public const string SettingsBelowRead = SettingsPermissionKeys.BelowRead;

    /// <summary>
    /// Set settings in every scope below the one where it is held (<c>settings.below.update</c>). Does not
    /// count at that scope itself: <see cref="SettingsUpdate"/> does, and it does not allow reading.
    /// </summary>
    public const string SettingsBelowUpdate = SettingsPermissionKeys.BelowUpdate;

    /// <summary>
    /// Clear settings in every scope below the one where it is held (<c>settings.below.delete</c>). Does not
    /// count at that scope itself: <see cref="SettingsDelete"/> does.
    /// </summary>
    public const string SettingsBelowDelete = SettingsPermissionKeys.BelowDelete;

    /// <summary>See the stored events (GU-125, <c>events.read</c>): at an organization its events, at the system all of them.</summary>
    public const string EventsRead = EventsPermissionKeys.Read;

    /// <summary>Retry or dismiss a failed event delivery (GU-125, <c>events.retry</c>).</summary>
    public const string EventsRetry = EventsPermissionKeys.Retry;

    /// <summary>See the audit log (GU-39, <c>audit.read</c>): at an organization its entries, at the system all of them.</summary>
    public const string AuditRead = AuditPermissionKeys.Read;

    /// <summary>See an item's object-level grants (GU-40, <c>security.grants.read</c>).</summary>
    public const string SecurityGrantsRead = SecurityPermissionKeys.GrantsRead;

    /// <summary>Grant a role a policy on an item (GU-40, <c>security.grants.create</c>).</summary>
    public const string SecurityGrantsCreate = SecurityPermissionKeys.GrantsCreate;

    /// <summary>Revoke an object-level grant (GU-40, <c>security.grants.delete</c>).</summary>
    public const string SecurityGrantsDelete = SecurityPermissionKeys.GrantsDelete;

    /// <summary>Apply waiting grant changes (GU-40, <c>security.grants.apply</c>).</summary>
    public const string SecurityGrantsApply = SecurityPermissionKeys.GrantsApply;

}
