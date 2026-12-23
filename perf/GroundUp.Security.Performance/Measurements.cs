using GroundUp.Security.Performance.Model;
using Microsoft.EntityFrameworkCore;

namespace GroundUp.Security.Performance;

/// <summary>The read measurements of Requirement 1.2, against the targets of D20.</summary>
public static class Measurements
{
    private const int PageSize = 50;
    private const int CountCap = 10_000;
    private const double PageTarget = 200, FetchTarget = 20, SetTarget = 1000;

    public static async Task RunAsync(Runner run, Dataset d)
    {
        var big = d.BigScope;
        Guid[] one = d.PairsFor(big, 1), ten = d.PairsFor(big, 10), oneRole = d.Roles[..1];
        Guid[] allow = d.AllowRead, deny = d.DenyRead;
        IQueryable<PerfRecord> Big(PerfDbContext db) => db.Records.AsNoTracking().Where(r => r.ScopeId == big);
        IQueryable<PerfEffectiveGrant> Eg(PerfDbContext db) => db.EffectiveGrants.AsNoTracking();
        static IQueryable<PerfRecord> Page(IQueryable<PerfRecord> q) => q.OrderByDescending(r => r.CreatedAt).ThenBy(r => r.Id).Take(PageSize);
        static async Task<long> List(IQueryable<PerfRecord> q) => (await q.Select(r => r.Id).ToListAsync()).Count;
        static async Task<long> Capped(IQueryable<PerfRecord> q) => await q.Take(CountCap + 1).CountAsync();

        const string listGroup = "List: first page of 50, newest first, one big scope";
        await run.MeasureAsync(listGroup, "No security (baseline)", db => List(Page(Big(db))));
        await run.MeasureAsync(listGroup, "Explicit, Exists, 1 role", db => List(Page(Big(db).ExplicitExists(Eg(db), one, allow, deny))), PageTarget);
        await run.MeasureAsync(listGroup, "Explicit, Exists, 10 roles", db => List(Page(Big(db).ExplicitExists(Eg(db), ten, allow, deny))), PageTarget);
        await run.MeasureAsync(listGroup, "Explicit, scope and role, 1 role", db => List(Page(Big(db).ExplicitScopeRole(Eg(db), big, oneRole, allow, deny))), PageTarget);
        await run.MeasureAsync(listGroup, "Explicit, Two-step, 1 role", async db =>
            await List(Page(Big(db).InItems(await AccessFilters.VisibleItemsAsync(db, one, allow, deny)))), PageTarget);
        await run.MeasureAsync(listGroup, "Implied, Exists, 1 role", db => List(Page(Big(db).ImpliedExists(Eg(db), one, deny))), PageTarget);
        await run.MeasureAsync(listGroup, "Implied, Two-step, 1 role", async db =>
            await List(Page(Big(db).NotInItems(await AccessFilters.DeniedItemsAsync(db, one, deny)))), PageTarget);
        await run.MeasureAsync(listGroup, "Explicit, Exists, 1 role, Priority = 1", db => List(Page(Big(db).Where(r => r.Priority == 1).ExplicitExists(Eg(db), one, allow, deny))), PageTarget);
        await run.MeasureAsync(listGroup, "No security, sorted by title (baseline)", db => List(Big(db).OrderBy(r => r.Title).ThenBy(r => r.Id).Take(PageSize)));
        await run.MeasureAsync(listGroup, "Explicit, Exists, 1 role, sorted by title", db => List(Big(db).ExplicitExists(Eg(db), one, allow, deny).OrderBy(r => r.Title).ThenBy(r => r.Id).Take(PageSize)), PageTarget);
        await run.ExplainAsync("List, Explicit, Exists, 1 role", db => Page(Big(db).ExplicitExists(Eg(db), one, allow, deny)));

        const string countGroup = "Count, one big scope";
        await run.MeasureAsync(countGroup, "No security, exact (baseline)", db => Big(db).LongCountAsync());
        await run.MeasureAsync(countGroup, "Explicit, Exists, 1 role, exact", db => Big(db).ExplicitExists(Eg(db), one, allow, deny).LongCountAsync(), PageTarget);
        await run.MeasureAsync(countGroup, "Explicit, Exists, 10 roles, exact", db => Big(db).ExplicitExists(Eg(db), ten, allow, deny).LongCountAsync(), PageTarget);
        await run.MeasureAsync(countGroup, "Explicit, Two-step, 1 role, exact", async db =>
            await Big(db).InItems(await AccessFilters.VisibleItemsAsync(db, one, allow, deny)).LongCountAsync(), PageTarget);
        await run.MeasureAsync(countGroup, "Implied, Exists, 1 role, exact", db => Big(db).ImpliedExists(Eg(db), one, deny).LongCountAsync(), PageTarget);
        await run.MeasureAsync(countGroup, "Implied, Two-step, 1 role, exact", async db =>
            await Big(db).NotInItems(await AccessFilters.DeniedItemsAsync(db, one, deny)).LongCountAsync(), PageTarget);
        await run.MeasureAsync(countGroup, $"Explicit, Exists, 1 role, capped at {CountCap:N0}", db => Capped(Big(db).ExplicitExists(Eg(db), one, allow, deny)), PageTarget);
        await run.MeasureAsync(countGroup, $"Explicit, Two-step, 1 role, capped at {CountCap:N0}", async db =>
            await Capped(Big(db).InItems(await AccessFilters.VisibleItemsAsync(db, one, allow, deny))), PageTarget);
        await run.ExplainAsync("Count, Explicit, Exists, 1 role", db => Big(db).ExplicitExists(Eg(db), one, allow, deny).Select(r => r.Id), count: true);
        await using (var db = new PerfDbContext(run.Options))
        {
            var visible = await AccessFilters.VisibleItemsAsync(db, one, allow, deny);
            await run.ExplainAsync("Count, Explicit, Two-step, 1 role (step two)", x => Big(x).InItems(visible).Select(r => r.Id), count: true);
        }

        const string fetchGroup = "Fetch by id";
        await run.MeasureAsync(fetchGroup, "Explicit, Exists, a record the person sees", async db =>
            await Big(db).Where(r => r.Id == d.VisibleId).ExplicitExists(Eg(db), one, allow, deny).CountAsync(), FetchTarget);
        await run.MeasureAsync(fetchGroup, "Explicit, Exists, a record the person does not see", async db =>
            await Big(db).Where(r => r.Id == d.HiddenId).ExplicitExists(Eg(db), one, allow, deny).CountAsync(), FetchTarget);

        const string setGroup = "Set-based check: update 100,000 records";
        var ids = d.SampleIds;
        await run.MeasureAsync(setGroup, "No security (baseline)", async db => (await db.Records.AsNoTracking().Where(r => ids.Contains(r.Id)).Select(r => r.Id).ToListAsync()).Count);
        await run.MeasureAsync(setGroup, "Explicit, Exists, 1 role", async db =>
            (await db.Records.AsNoTracking().Where(r => ids.Contains(r.Id)).ExplicitExists(Eg(db), one, d.AllowUpdate, d.DenyUpdate).Select(r => r.Id).ToListAsync()).Count, SetTarget);
        await run.MeasureAsync(setGroup, "Explicit, Two-step, 1 role", async db =>
        {
            var visible = await AccessFilters.VisibleItemsAsync(db, one, d.AllowUpdate, d.DenyUpdate);
            return (await db.Records.AsNoTracking().Where(r => ids.Contains(r.Id)).InItems(visible).Select(r => r.Id).ToListAsync()).Count;
        }, SetTarget);
        await run.ExplainAsync("Set check, Explicit, Exists", db => db.Records.AsNoTracking().Where(r => ids.Contains(r.Id)).ExplicitExists(Eg(db), one, d.AllowUpdate, d.DenyUpdate).Select(r => r.Id));

        var scopes = d.CrossScopes;
        var pairs = scopes.Select(s => PairKeys.Of(s, d.Roles[0])).ToArray();
        Guid[] explicitScopes = scopes[..(scopes.Length / 2)], impliedScopes = scopes[(scopes.Length / 2)..];
        IQueryable<PerfRecord> Cross(PerfDbContext db) => db.Records.AsNoTracking().Where(r => scopes.Contains(r.ScopeId));
        IQueryable<PerfRecord> Mixed(PerfDbContext db)
        {
            var eg = Eg(db);
            return Cross(db).Where(r => r.AccessKey == null
                || (explicitScopes.Contains(r.ScopeId)
                    && eg.Any(e => e.ItemId == r.AccessKey && pairs.Contains(e.PairKey) && allow.Contains(e.PolicyId))
                    && !eg.Any(e => e.ItemId == r.AccessKey && pairs.Contains(e.PairKey) && deny.Contains(e.PolicyId)))
                || (impliedScopes.Contains(r.ScopeId)
                    && !eg.Any(e => e.ItemId == r.AccessKey && pairs.Contains(e.PairKey) && deny.Contains(e.PolicyId))));
        }
        var crossGroup = $"Across {scopes.Length} scopes ({scopes.Length * d.Sizes.CrossRecordsPerScope:N0} records)";
        await run.MeasureAsync(crossGroup, "List, no security (baseline)", db => List(Page(Cross(db))));
        await run.MeasureAsync(crossGroup, "List, Explicit, Exists", db => List(Page(Cross(db).ExplicitExists(Eg(db), pairs, allow, deny))), PageTarget);
        await run.MeasureAsync(crossGroup, "List, Explicit, Two-step", async db =>
            await List(Page(Cross(db).InItems(await AccessFilters.VisibleItemsAsync(db, pairs, allow, deny)))), PageTarget);
        await run.MeasureAsync(crossGroup, "List, mixed modes (half Explicit, half Implied)", db => List(Page(Mixed(db))), PageTarget);
        await run.MeasureAsync(crossGroup, "Count, no security, exact (baseline)", db => Cross(db).LongCountAsync());
        await run.MeasureAsync(crossGroup, "Count, Explicit, Exists, exact", db => Cross(db).ExplicitExists(Eg(db), pairs, allow, deny).LongCountAsync(), PageTarget);
        await run.MeasureAsync(crossGroup, "Count, Explicit, Two-step, exact", async db =>
            await Cross(db).InItems(await AccessFilters.VisibleItemsAsync(db, pairs, allow, deny)).LongCountAsync(), PageTarget);
        await run.MeasureAsync(crossGroup, "Count, mixed modes, exact", db => Mixed(db).LongCountAsync(), PageTarget);
        await run.ExplainAsync("Across scopes, list, Explicit, Exists", db => Page(Cross(db).ExplicitExists(Eg(db), pairs, allow, deny)));

        var single = d.SingleScope;
        var singlePairs = d.PairsFor(single, 1);
        IQueryable<PerfRecord> Single(PerfDbContext db) => db.Records.AsNoTracking().Where(r => r.ScopeId == single);
        var singleGroup = $"Single-record grants ({d.Sizes.SingleRecords:N0} records, half restricted, {d.Sizes.SingleGrants:N0} granted)";
        await run.MeasureAsync(singleGroup, "List, no security (baseline)", db => List(Page(Single(db))));
        await run.MeasureAsync(singleGroup, "List, Explicit, Exists", db => List(Page(Single(db).ExplicitExists(Eg(db), singlePairs, allow, deny))), PageTarget);
        await run.MeasureAsync(singleGroup, "List, Explicit, Two-step", async db =>
            await List(Page(Single(db).InItems(await AccessFilters.VisibleItemsAsync(db, singlePairs, allow, deny)))), PageTarget);
        await run.MeasureAsync(singleGroup, "Count, no security, exact (baseline)", db => Single(db).LongCountAsync());
        await run.MeasureAsync(singleGroup, "Count, Explicit, Exists, exact", db => Single(db).ExplicitExists(Eg(db), singlePairs, allow, deny).LongCountAsync(), PageTarget);
        await run.MeasureAsync(singleGroup, "Count, Explicit, Two-step, exact", async db =>
            await Single(db).InItems(await AccessFilters.VisibleItemsAsync(db, singlePairs, allow, deny)).LongCountAsync(), PageTarget);
        await run.ExplainAsync("Single-record, list, Explicit, Exists", db => Page(Single(db).ExplicitExists(Eg(db), singlePairs, allow, deny)));
    }
}
