using System.Diagnostics;
using GroundUp.Security.Performance.Model;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace GroundUp.Security.Performance;

/// <summary>
/// Requirement 1.3: the recompute in C# (design E4) on trees of each size. One recompute is: take the scope's lock,
/// load its tree and grants, compute the changed subtree, delete its old rows, write the new ones. Written with COPY
/// (Postgres-only, allowed in Data.Postgres) and, for the whole tree, with EF's batched inserts for comparison.
/// </summary>
public static class RecomputeMeasurements
{
    private const int Runs = 3;

    public static async Task RunAsync(Runner run, Dataset d)
    {
        foreach (var (size, scope) in d.TreeScopes.OrderBy(t => t.Key))
        {
            var group = $"Recompute, a tree of {size:N0} containers";
            var (tree, _) = await LoadAsync(run.Options, scope);
            var tops = tree.Where(c => c.ParentId is null).ToList();
            var children = tree.Where(c => c.ParentId is not null).ToLookup(c => c.ParentId!.Value);

            await TimeAsync(run, group, "Whole tree, COPY", scope, null, useCopy: true);
            await TimeAsync(run, group, "Whole tree, EF inserts", scope, null, useCopy: false);

            // A grant on the top container with the largest subtree
            var biggestTop = tops.OrderByDescending(t => Subtree(children, t.Id).Count).First();
            await AddGrantAsync(run.Options, DataBuilder.Grant(scope, biggestTop.Id, d.Roles[5], d.AllowRead[0]));
            await TimeAsync(run, group, $"Grant on a top container ({Subtree(children, biggestTop.Id).Count:N0} below and itself)", scope, biggestTop.Id, useCopy: true);

            // A Deny deep down
            var depths = Depths(tree);
            var deep = tree.Where(c => depths[c.Id] >= 4).OrderByDescending(c => Subtree(children, c.Id).Count).First();
            await AddGrantAsync(run.Options, DataBuilder.Grant(scope, deep.Id, d.Roles[0], d.DenyRead[0]));
            await TimeAsync(run, group, $"Deny deep down ({Subtree(children, deep.Id).Count:N0} below and itself)", scope, deep.Id, useCopy: true);

            // Move the largest subtree under the first top container to the second
            var moved = children[tops[0].Id].OrderByDescending(c => Subtree(children, c.Id).Count).First();
            var target = tops.First(t => t.Id != tops[0].Id);
            await using (var db = new PerfDbContext(run.Options))
                await db.Containers.Where(c => c.Id == moved.Id).ExecuteUpdateAsync(s => s.SetProperty(c => c.ParentId, target.Id));
            await TimeAsync(run, group, $"Move a subtree ({Subtree(children, moved.Id).Count:N0} containers)", scope, moved.Id, useCopy: true);
        }
    }

    private static async Task TimeAsync(Runner run, string group, string name, Guid scope, Guid? root, bool useCopy)
    {
        var parts = new List<(double Lock, double Load, double Compute, double Write, double Total, long Rows)>();
        for (var i = 0; i < Runs; i++)
            parts.Add(await RecomputeAsync(run.Options, scope, root, useCopy));
        var median = parts.OrderBy(p => p.Total).ElementAt(parts.Count / 2);
        run.Add(new Result(group, $"{name}: total", median.Total, parts.Max(p => p.Total), median.Rows, null));
        run.Add(new Result(group, $"{name}: load {median.Load:N0} ms, compute {median.Compute:N0} ms, write {median.Write:N0} ms", median.Total, median.Total, median.Rows, null));
    }

    private static async Task<(double Lock, double Load, double Compute, double Write, double Total, long Rows)> RecomputeAsync(
        DbContextOptions<PerfDbContext> options, Guid scope, Guid? root, bool useCopy)
    {
        var total = Stopwatch.StartNew();
        await using var db = new PerfDbContext(options);
        db.Database.SetCommandTimeout(TimeSpan.FromMinutes(10));
        db.ChangeTracker.AutoDetectChangesEnabled = false;
        await using var transaction = await db.Database.BeginTransactionAsync();

        var watch = Stopwatch.StartNew();
        await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock({0})", LockKey(scope));
        var lockMs = watch.Elapsed.TotalMilliseconds;

        watch.Restart();
        var tree = await db.Containers.AsNoTracking().Where(c => c.ScopeId == scope).ToListAsync();
        var grants = await db.Grants.AsNoTracking().Where(g => g.ScopeId == scope).ToListAsync();
        var loadMs = watch.Elapsed.TotalMilliseconds;

        watch.Restart();
        var rows = EffectiveGrantCalculator.Compute(tree, grants, root);
        var children = tree.Where(c => c.ParentId is not null).ToLookup(c => c.ParentId!.Value);
        var items = root is Guid r ? Subtree(children, r).ToArray() : tree.Select(c => c.Id).ToArray();
        var computeMs = watch.Elapsed.TotalMilliseconds;

        watch.Restart();
        await db.EffectiveGrants.Where(e => items.Contains(e.ItemId)).ExecuteDeleteAsync();
        if (useCopy)
        {
            await BulkCopy.EffectiveGrantsAsync((NpgsqlConnection)db.Database.GetDbConnection(), rows);
        }
        else
        {
            db.EffectiveGrants.AddRange(rows);
            await db.SaveChangesAsync();
        }
        await transaction.CommitAsync();
        var writeMs = watch.Elapsed.TotalMilliseconds;

        return (lockMs, loadMs, computeMs, writeMs, total.Elapsed.TotalMilliseconds, rows.Count);
    }

    private static async Task AddGrantAsync(DbContextOptions<PerfDbContext> options, PerfGrant grant)
    {
        await using var db = new PerfDbContext(options);
        db.Grants.Add(grant);
        await db.SaveChangesAsync();
    }

    private static List<Guid> Subtree(ILookup<Guid, PerfContainer> children, Guid root)
    {
        var ids = new List<Guid>();
        var stack = new Stack<Guid>([root]);
        while (stack.Count > 0)
        {
            var id = stack.Pop();
            ids.Add(id);
            foreach (var c in children[id])
                stack.Push(c.Id);
        }
        return ids;
    }

    private static Dictionary<Guid, int> Depths(List<PerfContainer> tree)
    {
        var children = tree.Where(c => c.ParentId is not null).ToLookup(c => c.ParentId!.Value);
        var depths = new Dictionary<Guid, int>(tree.Count);
        var stack = new Stack<(Guid Id, int Depth)>(tree.Where(c => c.ParentId is null).Select(c => (c.Id, 0)));
        while (stack.Count > 0)
        {
            var (id, depth) = stack.Pop();
            depths[id] = depth;
            foreach (var c in children[id])
                stack.Push((c.Id, depth + 1));
        }
        return depths;
    }

    private static async Task<(List<PerfContainer> Tree, List<PerfGrant> Grants)> LoadAsync(DbContextOptions<PerfDbContext> options, Guid scope)
    {
        await using var db = new PerfDbContext(options);
        return (await db.Containers.AsNoTracking().Where(c => c.ScopeId == scope).ToListAsync(),
            await db.Grants.AsNoTracking().Where(g => g.ScopeId == scope).ToListAsync());
    }

    private static long LockKey(Guid scope) => BitConverter.ToInt64(scope.ToByteArray(), 0);
}
