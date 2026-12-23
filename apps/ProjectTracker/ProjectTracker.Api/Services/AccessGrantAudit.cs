using GroundUp.Audit.Core;
using GroundUp.Security.Events;

namespace ProjectTracker.Api.Services;

/// <summary>
/// The Audit log's entries for the grants on areas (GU-40): who gave or took a role's policy on an area, with the
/// role, the policy and whether the change waits to be applied. The events carry ids, so the entry keeps them as
/// details; the record is the area.
/// </summary>
public static class AccessGrantAudit
{
    /// <summary>The entry for a grant.</summary>
    public static AuditDescription Granted(AccessGrantedEvent e) => new(
        "access.granted",
        new AuditRecord(e.ItemType, e.ItemId.ToString(), null),
        $"gave a role a policy on this {Noun(e.ItemType)}",
        Details(e.RoleId, e.PolicyId, e.Deferred));

    /// <summary>The entry for a revocation.</summary>
    public static AuditDescription Revoked(AccessRevokedEvent e) => new(
        "access.revoked",
        new AuditRecord(e.ItemType, e.ItemId.ToString(), null),
        $"took a role's policy on this {Noun(e.ItemType)} away",
        Details(e.RoleId, e.PolicyId, e.Deferred));

    private static string Noun(string itemType) => itemType == nameof(Entities.Area) ? "area" : "item";

    private static object Details(Guid roleId, Guid policyId, bool deferred) => new { roleId, policyId, deferred };
}
