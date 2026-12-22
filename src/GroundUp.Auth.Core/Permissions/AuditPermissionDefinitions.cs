using GroundUp.Auth.Core.Enums;
using GroundUp.Core.Constants;

namespace GroundUp.Auth.Core.Permissions;

/// <summary>
/// The permission that guards the audit log (GU-39). Held at an organization it covers that organization's entries; at
/// the system, every entry. The key string is in <see cref="AuditPermissionKeys"/>, which the audit service shares.
/// A record's history is not guarded by it: whoever may read the record sees its history.
/// </summary>
public sealed class AuditPermissionDefinitions : IPermissionDefinitionProvider
{
    private const string ListNote = "A permission's name and description, shown in lists and tooltips while someone builds a policy. ";
    private const string AuditTerm = "The \"audit log\" is the record of who changed what and when, with the values before and after, kept for review. ";
    private const string KeyTerm = "Do not translate the permission key (for example audit.read).";

    private static readonly IReadOnlyList<PermissionDefinition> Definitions =
    [
        new(AuditPermissionKeys.Read, "Read Audit Log",
            "Lets someone see the organization's audit log on the Audit log page: who changed what and when, with the values before and after, and the actions the app records (for example a changed key). Held at the system, it covers every organization's entries and the system's own. A record's own history (for example on an issue) needs only the right to read that record.",
            ListNote + AuditTerm + KeyTerm,
            PermissionAccessLevel.Read, []),
    ];

    /// <inheritdoc />
    public IReadOnlyList<PermissionDefinition> GetDefinitions() => Definitions;
}