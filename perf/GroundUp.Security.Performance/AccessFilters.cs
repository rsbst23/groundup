using GroundUp.Security.Performance.Model;
using Microsoft.EntityFrameworkCore;

namespace GroundUp.Security.Performance;

/// <summary>
/// The query shapes compared by the test, as EF LINQ (the SQL is what a secured repository would send).
/// <list type="bullet">
/// <item><b>Exists:</b> one query; each record's access key is looked up in the effective grants (correlated EXISTS).</item>
/// <item><b>Scope and role:</b> as Exists, matching the scope and role columns instead of the pair key (design E2's alternative).</item>
/// <item><b>Two-step:</b> first the item ids the person may see (or is denied), then the records with <c>AccessKey = ANY(ids)</c>.</item>
/// </list>
/// Records without an access key are visible in every shape.
/// </summary>
public static class AccessFilters
{
    public static IQueryable<PerfRecord> ExplicitExists(
        this IQueryable<PerfRecord> records, IQueryable<PerfEffectiveGrant> grants, Guid[] pairs, Guid[] allow, Guid[] deny) =>
        records.Where(r => r.AccessKey == null
            || (grants.Any(e => e.ItemId == r.AccessKey && pairs.Contains(e.PairKey) && allow.Contains(e.PolicyId))
                && !grants.Any(e => e.ItemId == r.AccessKey && pairs.Contains(e.PairKey) && deny.Contains(e.PolicyId))));

    public static IQueryable<PerfRecord> ImpliedExists(
        this IQueryable<PerfRecord> records, IQueryable<PerfEffectiveGrant> grants, Guid[] pairs, Guid[] deny) =>
        records.Where(r => r.AccessKey == null
            || !grants.Any(e => e.ItemId == r.AccessKey && pairs.Contains(e.PairKey) && deny.Contains(e.PolicyId)));

    public static IQueryable<PerfRecord> ExplicitScopeRole(
        this IQueryable<PerfRecord> records, IQueryable<PerfEffectiveGrant> grants, Guid scopeId, Guid[] roles, Guid[] allow, Guid[] deny) =>
        records.Where(r => r.AccessKey == null
            || (grants.Any(e => e.ItemId == r.AccessKey && e.ScopeId == scopeId && roles.Contains(e.RoleId) && allow.Contains(e.PolicyId))
                && !grants.Any(e => e.ItemId == r.AccessKey && e.ScopeId == scopeId && roles.Contains(e.RoleId) && deny.Contains(e.PolicyId))));

    /// <summary>Step one of Two-step, Explicit: the items with an Allow and no Deny for the person.</summary>
    public static async Task<Guid[]> VisibleItemsAsync(PerfDbContext db, Guid[] pairs, Guid[] allow, Guid[] deny, CancellationToken ct = default)
    {
        var allowed = await db.EffectiveGrants.AsNoTracking()
            .Where(e => pairs.Contains(e.PairKey) && allow.Contains(e.PolicyId))
            .Select(e => e.ItemId).Distinct().ToListAsync(ct);
        var denied = await DeniedItemsAsync(db, pairs, deny, ct);
        return allowed.Except(denied).ToArray();
    }

    /// <summary>Step one of Two-step, Implied: the items with a Deny for the person.</summary>
    public static async Task<Guid[]> DeniedItemsAsync(PerfDbContext db, Guid[] pairs, Guid[] deny, CancellationToken ct = default) =>
        (await db.EffectiveGrants.AsNoTracking()
            .Where(e => pairs.Contains(e.PairKey) && deny.Contains(e.PolicyId))
            .Select(e => e.ItemId).Distinct().ToListAsync(ct)).ToArray();

    public static IQueryable<PerfRecord> InItems(this IQueryable<PerfRecord> records, Guid[] visible) =>
        records.Where(r => r.AccessKey == null || visible.Contains(r.AccessKey.Value));

    public static IQueryable<PerfRecord> NotInItems(this IQueryable<PerfRecord> records, Guid[] denied) =>
        records.Where(r => r.AccessKey == null || !denied.Contains(r.AccessKey.Value));
}
