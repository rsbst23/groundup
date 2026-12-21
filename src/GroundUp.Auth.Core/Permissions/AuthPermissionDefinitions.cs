using GroundUp.Auth.Core.Enums;

namespace GroundUp.Auth.Core.Permissions;

/// <summary>
/// The 26 permissions of the auth module (GU-118): roles, the policies attached to them, members,
/// invitations, join links, policies, the permission catalogue, delegation to the scopes below, and an enterprise
/// organization's sign-in (GU-69 part 2).
/// Each says what it allows, where it shows up, what it does not include and what it is used with;
/// the translator note gives a translator or an LLM the meaning of each term.
/// The settings permissions are in <see cref="SettingsPermissionDefinitions"/>.
/// </summary>
public sealed class AuthPermissionDefinitions : IPermissionDefinitionProvider
{
    private const string ListNote = "A permission's name and description, shown in lists and tooltips while someone builds a policy. ";
    private const string ScopeTerm = "\"Scope\" is a place where access and settings apply: the whole system, an organization, or a part inside an organization. ";
    private const string RoleTerm = "\"Role\" is a named set of permissions, given through its policies, that members hold. ";
    private const string PolicyTerm = "\"Policy\" is a named list of permissions, each marked Allow or Deny, attached to roles. ";
    private const string AdminTerm = "\"Tenant Admin\" and \"System Admin\" are fixed role names and stay in English. ";
    private const string KeyTerm = "Do not translate the permission key (for example auth.roles.read).";

    private static readonly IReadOnlyList<PermissionDefinition> Definitions =
    [
        // ---- Roles ----
        D(PermissionKeysAuth.RolesRead, "Read Roles", PermissionAccessLevel.Read,
            "Lets someone list roles and open a role to see its policies, its members and the permissions it grants. Opens the Roles page. Does not allow creating or changing roles, attaching policies, or giving roles to people. Usually held with Read Members.",
            ListNote + RoleTerm + "\"Read\" means to view, not to change. " + KeyTerm),
        D(PermissionKeysAuth.RolesCreate, "Create Roles", PermissionAccessLevel.Write,
            "Lets someone create a new role from the Roles page, naming it and choosing the scope it is defined in and who it is for. Does not allow changing a role afterwards (Update Roles), attaching policies to it (Attach Policies to Roles) or giving it to anyone (Assign Roles). Usually held with Read Roles.",
            ListNote + RoleTerm + ScopeTerm + KeyTerm,
            PermissionKeysAuth.RolesRead),
        D(PermissionKeysAuth.RolesUpdate, "Update Roles", PermissionAccessLevel.Write,
            "Lets someone change a role's name and description, and set or clear the role that new members get by default. Does not allow attaching or detaching policies (those are their own permissions), creating or deleting roles, or giving the role to anyone. Usually held with Read Roles.",
            ListNote + RoleTerm + "The \"default role\" is the role a person gets when they join without being given one. " + KeyTerm,
            PermissionKeysAuth.RolesRead),
        D(PermissionKeysAuth.RolesDelete, "Delete Roles", PermissionAccessLevel.Write,
            "Lets someone delete a role that is not in use: nobody holds it, it is not the default role, and no scope gives it to its members. The refusal says why when it is in use. Does not allow creating or changing roles. Usually held with Read Roles.",
            ListNote + RoleTerm + "\"Delete\" removes the role permanently. " + KeyTerm,
            PermissionKeysAuth.RolesRead),
        D(PermissionKeysAuth.RolesAssign, "Assign Roles", PermissionAccessLevel.PermissionsManagement,
            "Lets someone give a role to a member, or take it away, in the scope they are in, from the Members page or a role's page. Does not include the built-in Admin roles: Tenant Admin only goes to a Tenant Admin, System Admin only to a System Admin. Held at a scope above, it counts in the scopes below only together with Delegate to Scopes Below. Usually held with Read Members and Read Roles.",
            ListNote + RoleTerm + ScopeTerm + AdminTerm + "\"Assign\" means to give or take away a role, not to delegate work. " + KeyTerm,
            PermissionKeysAuth.MembersRead, PermissionKeysAuth.RolesRead),
        D(PermissionKeysAuth.RolePoliciesCreate, "Attach Policies to Roles", PermissionAccessLevel.PermissionsManagement,
            "Lets someone attach a policy to a role, so everyone who holds the role gets what the policy allows and is refused what it denies. Does not allow editing the policy itself (Update Policies) or giving the role to anyone (Assign Roles). Usually held with Read Roles and Read Policies.",
            ListNote + RoleTerm + PolicyTerm + "\"Attach\" links an existing policy to a role; it does not create a policy. " + KeyTerm,
            PermissionKeysAuth.RolesRead, PermissionKeysAuth.PoliciesRead),
        D(PermissionKeysAuth.RolePoliciesDelete, "Detach Policies from Roles", PermissionAccessLevel.PermissionsManagement,
            "Lets someone detach a policy from a role, so everyone who holds the role loses what the policy allowed. Does not delete the policy, which other roles may still use (Delete Policies). Usually held with Read Roles and Read Policies.",
            ListNote + RoleTerm + PolicyTerm + "\"Detach\" unlinks a policy from a role without deleting it. " + KeyTerm,
            PermissionKeysAuth.RolesRead, PermissionKeysAuth.PoliciesRead),

        // ---- Members ----
        D(PermissionKeysAuth.MembersRead, "Read Members", PermissionAccessLevel.Read,
            "Lets someone list the members of the scope they are in, with their status and roles, and open one member. Opens the Members page. Does not allow removing members (Remove Members), giving roles (Assign Roles) or inviting people. Usually held with Read Roles.",
            ListNote + ScopeTerm + "A \"member\" is a person who belongs to a scope. " + KeyTerm),
        D(PermissionKeysAuth.MembersCreate, "Add Members", PermissionAccessLevel.Write,
            "Lets someone add people who already belong to the scope above to the scope they are in, from the Members page (Add members), with an optional role. Does not allow removing members (Remove Members), inviting people from outside (Send Invitations), or giving the role: that needs Assign Roles. Usually held with Read Members.",
            ListNote + ScopeTerm + "A \"member\" is a person who belongs to a scope; \"Add\" makes an existing person of the scope above a member of this one. " + KeyTerm,
            PermissionKeysAuth.MembersRead),
        D(PermissionKeysAuth.MembersDelete, "Remove Members", PermissionAccessLevel.Write,
            "Lets someone remove a member from the scope they are in, which ends their membership and the roles they hold there. The last administrator cannot be removed. Does not delete the person's account or their membership in other scopes. Usually held with Read Members.",
            ListNote + ScopeTerm + "A \"member\" is a person who belongs to a scope; removing ends that membership only. " + KeyTerm,
            PermissionKeysAuth.MembersRead),

        // ---- Invitations ----
        D(PermissionKeysAuth.InvitationsRead, "Read Invitations", PermissionAccessLevel.Read,
            "Lets someone list the invitations to the organization with their status (pending, accepted, expired or revoked) and when they expire. Opens the Invitations page. Does not allow sending, resending or revoking an invitation. Usually held with the other invitation permissions.",
            ListNote + "An \"invitation\" is an email that lets one named person join an organization with a chosen role. " + KeyTerm),
        D(PermissionKeysAuth.InvitationsCreate, "Send Invitations", PermissionAccessLevel.Write,
            "Lets someone invite a person by email to join the organization with a chosen role, with an optional expiry. Does not allow resending (Resend Invitations) or withdrawing an invitation (Revoke Invitations). Usually held with Read Invitations.",
            ListNote + "An \"invitation\" is an email that lets one named person join an organization with a chosen role. \"Send\" creates and emails it. " + KeyTerm,
            PermissionKeysAuth.InvitationsRead),
        D(PermissionKeysAuth.InvitationsUpdate, "Resend Invitations", PermissionAccessLevel.Write,
            "Lets someone resend a pending or expired invitation. The old link stops working and a new one is sent. Does not allow creating a new invitation or revoking one. Usually held with Read Invitations.",
            ListNote + "An \"invitation\" is an email that lets one named person join an organization with a chosen role. \"Resend\" issues a new link and cancels the old one. " + KeyTerm,
            PermissionKeysAuth.InvitationsRead),
        D(PermissionKeysAuth.InvitationsRevoke, "Revoke Invitations", PermissionAccessLevel.Write,
            "Lets someone withdraw an invitation that has not been accepted, so its link no longer works. The invitation stays in the list as revoked. Does not allow sending or resending invitations. Usually held with Read Invitations.",
            ListNote + "An \"invitation\" is an email that lets one named person join an organization with a chosen role. \"Revoke\" withdraws it but keeps its record. " + KeyTerm,
            PermissionKeysAuth.InvitationsRead),

        // ---- Join links ----
        D(PermissionKeysAuth.JoinLinksRead, "Read Join Links", PermissionAccessLevel.Read,
            "Lets someone list the organization's join links with their role, number of uses, expiry and status. Opens the Join links page. A link's address is shown only once, when it is created or regenerated. Does not allow creating, regenerating or revoking links.",
            ListNote + "A \"join link\" is a shareable web address that lets anyone who has it join an organization with a chosen role. " + KeyTerm),
        D(PermissionKeysAuth.JoinLinksCreate, "Create Join Links", PermissionAccessLevel.Write,
            "Lets someone create a link that lets anyone who has it join the organization with a chosen role, with an optional limit on uses and an expiry. The address is shown once. Does not allow regenerating or revoking links. Usually held with Read Join Links.",
            ListNote + "A \"join link\" is a shareable web address that lets anyone who has it join an organization with a chosen role. " + KeyTerm,
            PermissionKeysAuth.JoinLinksRead),
        D(PermissionKeysAuth.JoinLinksUpdate, "Regenerate Join Links", PermissionAccessLevel.Write,
            "Lets someone replace a join link's address with a new one. The old address stops working and the new one is shown once. Does not allow creating or revoking links. Usually held with Read Join Links.",
            ListNote + "A \"join link\" is a shareable web address that lets anyone who has it join an organization. \"Regenerate\" gives the same link a new address and cancels the old one. " + KeyTerm,
            PermissionKeysAuth.JoinLinksRead),
        D(PermissionKeysAuth.JoinLinksRevoke, "Revoke Join Links", PermissionAccessLevel.Write,
            "Lets someone withdraw a join link so nobody can join with it any more. The link stays in the list as revoked, and people who already joined keep their access. Does not allow creating or regenerating links. Usually held with Read Join Links.",
            ListNote + "A \"join link\" is a shareable web address that lets anyone who has it join an organization. \"Revoke\" withdraws it but keeps its record. " + KeyTerm,
            PermissionKeysAuth.JoinLinksRead),

        // ---- Scopes ----
        D(PermissionKeysAuth.ScopesDelegate, "Delegate to Scopes Below", PermissionAccessLevel.PermissionsManagement,
            "Lets a management right held at a scope count in the scopes below it, where roles are not inherited: with it, someone who may assign roles or remove members here may do so in the scopes below too, and sees every scope below in lists and trees. Does not grant any management right by itself. The built-in Admin roles hold it.",
            ListNote + ScopeTerm + "\"Below\" means inside: a scope below an organization is a part of it. \"Delegate\" means to let a right reach further, not to hand work to someone. " + KeyTerm),

        // ---- Policies ----
        D(PermissionKeysAuth.PoliciesRead, "Read Policies", PermissionAccessLevel.Read,
            "Lets someone list policies and open one to see the permissions it allows and denies and the roles that use it. Opens the Policies page. Does not allow creating or changing policies, or browsing the permission catalogue (Read Permissions). Usually held with Read Permissions.",
            ListNote + PolicyTerm + "\"Allow\" grants a permission; \"Deny\" refuses it and wins over any Allow. " + KeyTerm),
        D(PermissionKeysAuth.PoliciesCreate, "Create Policies", PermissionAccessLevel.PermissionsManagement,
            "Lets someone create a new, empty policy with a name and description. Does not allow choosing its permissions (Update Policies) or attaching it to a role (Attach Policies to Roles). Usually held with Update Policies, Read Policies and Read Permissions.",
            ListNote + PolicyTerm + "A new policy is empty until permissions are added. " + KeyTerm,
            PermissionKeysAuth.PoliciesRead, PermissionKeysAuth.PermissionsRead),
        D(PermissionKeysAuth.PoliciesUpdate, "Update Policies", PermissionAccessLevel.PermissionsManagement,
            "Lets someone rename a policy and change its permissions: add or remove them, and mark each one Allow or Deny. A change applies to every role that uses the policy, on the next request. Does not allow creating or deleting policies. Usually held with Read Policies and Read Permissions.",
            ListNote + PolicyTerm + "\"Allow\" grants a permission; \"Deny\" refuses it and wins over any Allow. " + KeyTerm,
            PermissionKeysAuth.PoliciesRead, PermissionKeysAuth.PermissionsRead),
        D(PermissionKeysAuth.PoliciesDelete, "Delete Policies", PermissionAccessLevel.PermissionsManagement,
            "Lets someone delete a policy that no role uses. The refusal names the roles that still use it. Does not allow creating or changing policies. Usually held with Read Policies and Read Permissions.",
            ListNote + PolicyTerm + "\"Delete\" removes the policy permanently. " + KeyTerm,
            PermissionKeysAuth.PoliciesRead, PermissionKeysAuth.PermissionsRead),

        // ---- Permission catalogue ----
        D(PermissionKeysAuth.PermissionsRead, "Read Permissions", PermissionAccessLevel.Read,
            "Lets someone browse the catalogue of permissions that policies can grant: each key, its name and description, and the module it belongs to. The policy editor's Available list uses it. Does not allow changing any policy (Update Policies).",
            ListNote + "The \"catalogue\" is the list of every permission that exists; a \"module\" is the part of the product that defines a permission, such as auth or settings. " + KeyTerm),

        // ---- Sign-in of an enterprise organization (GU-69 part 2) ----
        D(PermissionKeysAuth.SignInRead, "Read Sign-in Settings", PermissionAccessLevel.Read,
            "Lets someone see how people sign in to an enterprise organization: who may join at their first sign-in (anyone the company's sign-in lets through, or invited people only), the company's sign-in that people are sent to, and the address of the organization's sign-in console. Opens the Sign-in page. Does not allow changing them (Update Sign-in Settings).",
            ListNote + SignInTerm + KeyTerm),
        D(PermissionKeysAuth.SignInUpdate, "Update Sign-in Settings", PermissionAccessLevel.PermissionsManagement,
            "Lets someone change who may join an enterprise organization at their first sign-in, and which company sign-in people are sent to. A change applies to the next sign-in; members who already joined keep their access. Does not allow inviting people or giving roles. Usually held with Read Sign-in Settings.",
            ListNote + SignInTerm + "\"Join\" means becoming a member at the first sign-in. " + KeyTerm,
            PermissionKeysAuth.SignInRead)
    ];

    private const string SignInTerm = "An \"enterprise organization\" signs its people in through its own company sign-in (for example Entra ID or Okta), on its own address. ";

    /// <inheritdoc />
    public IReadOnlyList<PermissionDefinition> GetDefinitions() => Definitions;

    private static PermissionDefinition D(
        string key, string name, PermissionAccessLevel level, string description, string translatorNote, params string[] requires)
        => new(key, name, description, translatorNote, level, requires);
}
