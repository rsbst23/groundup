namespace GroundUp.Core.Constants;

/// <summary>
/// The permission keys that guard object-level grants (GU-40), shared by the security module and the auth module.
/// Checked at the scope of the item a grant is on (a project, a case). The definitions are in the auth module.
/// </summary>
public static class SecurityPermissionKeys
{
    /// <summary>See an item's grants, own and inherited, and the changes waiting to be applied.</summary>
    public const string GrantsRead = "security.grants.read";

    /// <summary>Grant a role a policy on an item.</summary>
    public const string GrantsCreate = "security.grants.create";

    /// <summary>Revoke a grant.</summary>
    public const string GrantsDelete = "security.grants.delete";

    /// <summary>Apply the changes waiting in a scope whose recompute is Deferred.</summary>
    public const string GrantsApply = "security.grants.apply";
}
