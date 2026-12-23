using GroundUp.Auth.Core.Enums;
using GroundUp.Core.Constants;

namespace GroundUp.Auth.Core.Permissions;

/// <summary>
/// The permissions that guard object-level grants (GU-40). Held at a scope (an organization, or a level below it), they
/// cover the grants of that scope's items. Granting and revoking change who may see and do what, so they are
/// Permissions management. The key strings are in <see cref="SecurityPermissionKeys"/>, shared with the security module.
/// </summary>
public sealed class SecurityPermissionDefinitions : IPermissionDefinitionProvider
{
    private const string ListNote = "A permission's name and description, shown in lists and tooltips while someone builds a policy. ";
    private const string GrantTerm = "A \"grant\" gives a role a policy on one item that holds records (an app may call it a folder, an area or a level), so only some people see or change those records. ";
    private const string KeyTerm = "Do not translate the permission key (for example security.grants.read).";
    private const string Note = ListNote + GrantTerm + KeyTerm;

    private static readonly IReadOnlyList<PermissionDefinition> Definitions =
    [
        new(SecurityPermissionKeys.GrantsRead, "Read Grants",
            "Lets someone see which roles have which policy on an item that holds records, including those it gets from the items above it, and the changes waiting to be applied.",
            Note, PermissionAccessLevel.Read, []),
        new(SecurityPermissionKeys.GrantsCreate, "Create Grants",
            "Lets someone give a role a policy on an item that holds records, so the role's holders may see or change those records as the policy allows, or are refused them.",
            Note, PermissionAccessLevel.PermissionsManagement, [SecurityPermissionKeys.GrantsRead]),
        new(SecurityPermissionKeys.GrantsDelete, "Delete Grants",
            "Lets someone remove a role's policy from an item that holds records.",
            Note, PermissionAccessLevel.PermissionsManagement, [SecurityPermissionKeys.GrantsRead]),
        new(SecurityPermissionKeys.GrantsApply, "Apply Grants",
            "Lets someone apply the grant changes waiting where they are applied together rather than at once.",
            Note, PermissionAccessLevel.PermissionsManagement, [SecurityPermissionKeys.GrantsRead]),
    ];

    /// <inheritdoc />
    public IReadOnlyList<PermissionDefinition> GetDefinitions() => Definitions;
}
