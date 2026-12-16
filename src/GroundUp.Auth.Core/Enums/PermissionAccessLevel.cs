namespace GroundUp.Auth.Core.Enums;

/// <summary>
/// How a permission affects the data it guards, as the access levels of an AWS IAM action (GU-118).
/// The policy editor groups and selects permissions by this level; the permission check never reads it.
/// A permission has exactly one level: the more sensitive one when an operation fits two.
/// </summary>
public enum PermissionAccessLevel
{
    /// <summary>Looks at data without changing it (the <c>read</c> operation).</summary>
    Read = 0,

    /// <summary>Creates, changes or removes data (<c>create</c>, <c>update</c>, <c>delete</c>, <c>revoke</c>).</summary>
    Write = 1,

    /// <summary>
    /// Changes who may do what: assigning roles, delegating a management right, and everything that
    /// edits a policy or attaches one to a role.
    /// </summary>
    PermissionsManagement = 2
}
