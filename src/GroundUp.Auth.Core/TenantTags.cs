namespace GroundUp.Auth.Core;

/// <summary>
/// The labels an organization carries in scope lists (GU-69), as <c>ScopeNodeInfo.Tags</c>.
/// </summary>
public static class TenantTags
{
    /// <summary>An enterprise organization: its own identity provider realm.</summary>
    public const string Enterprise = "enterprise";

    /// <summary>An enterprise organization still being created (its realm, client or first admin are not all in place).</summary>
    public const string Provisioning = "provisioning";
}
