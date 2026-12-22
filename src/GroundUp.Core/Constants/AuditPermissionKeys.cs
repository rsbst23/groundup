namespace GroundUp.Core.Constants;

/// <summary>
/// The permission key that guards the audit log (GU-39), shared by the audit service and the auth module. Held at an
/// organization it covers that organization's entries; at the system, every entry. The definition is in the auth module.
/// </summary>
public static class AuditPermissionKeys
{
    /// <summary>See the audit log: who changed what and when, with the old and new values.</summary>
    public const string Read = "audit.read";
}