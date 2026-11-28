namespace GroundUp.Auth.Core.Enums;

/// <summary>
/// What a policy does with a permission (GU-103), as in an AWS IAM policy statement. An explicit
/// <see cref="Deny"/> wins over any <see cref="Allow"/>; without an Allow the permission is not held.
/// </summary>
public enum PermissionEffect
{
    /// <summary>The policy grants the permission.</summary>
    Allow = 0,

    /// <summary>The policy explicitly refuses the permission, overriding any Allow.</summary>
    Deny = 1
}
