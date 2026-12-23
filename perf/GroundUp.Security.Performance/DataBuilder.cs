using GroundUp.Security.Performance.Model;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using NpgsqlTypes;

namespace GroundUp.Security.Performance;

/// <summary>
/// Builds the data: a big scope (records in a container tree with Allows and Denies), many small scopes, a scope of
/// single-record grants, and trees for the recompute. Records are generated in SQL; containers, grants and effective
/// grants are made in C# and loaded with COPY. Fixed seed: every run builds the same shapes.
/// </summary>
public sealed class DataBuilder(NpgsqlDataSource dataSource, DbContextOptions<PerfDbContext> options, Action<string> log)
{
    private const int MaxDepth = 6;
    private readonly Random _random = new(42);
    private static readonly DateTime Start = new(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);

    public async Task<Dataset> BuildAsync(Sizes sizes)
    {
        await using (var db = new PerfDbContext(options))
            await db.Database.EnsureCreatedAsync();
        await ExecAsync("ALTER TABLE \"Records\" DROP CONSTRAINT \"PK_Records\"");

        var tenant = NewId();
        var roles = Enumerable.Range(0, 20).Select(_ => NewId()).ToArray();
        var policies = Enumerable.Range(0, 10).Select(_ => NewId()).ToArray();
        Guid[] allowRead = policies[..6], allowUpdate = policies[..3], denyRead = [policies[7], policies[8]];
        Guid[] denyUpdate = [policies[9], .. denyRead];

        // The big scope
        var big = NewId();
        var bigTree = Tree(big, sizes.BigContainers, roots: 10);
        var bigGrants = BigGrants(big, bigTree, roles, policies);
        var bigEffective = EffectiveGrantCalculator.Compute(bigTree, bigGrants);
        log($"Big scope: {sizes.BigContainers:N0} containers, {bigGrants.Count:N0} grants, {bigEffective.Count:N0} effective rows");
        await InsertRecordsAsync(tenant, big, bigTree.Select(c => c.Id).ToArray(), sizes.BigRecords, nullShare: 0.05, 0);

        // Many small scopes
        var cross = Enumerable.Range(0, sizes.CrossScopes).Select(_ => NewId()).ToArray();
        var crossTrees = new List<PerfContainer>();
        var crossGrants = new List<PerfGrant>();
        var crossEffective = new List<PerfEffectiveGrant>();
        for (var i = 0; i < cross.Length; i++)
        {
            var tree = SmallTree(cross[i]);
            var grants = SmallGrants(cross[i], tree, roles, policies);
            crossTrees.AddRange(tree);
            crossGrants.AddRange(grants);
            crossEffective.AddRange(EffectiveGrantCalculator.Compute(tree, grants));
            await InsertRecordsAsync(tenant, cross[i], tree.Select(c => c.Id).ToArray(), sizes.CrossRecordsPerScope, nullShare: 0.1, offsetSeconds: i);
        }
        log($"{cross.Length} small scopes: {cross.Length * sizes.CrossRecordsPerScope:N0} records");

        // Single-record grants: half the records restricted by their own id
        var single = NewId();
        await InsertRecordsAsync(tenant, single, [], sizes.SingleRecords, nullShare: 1, offsetSeconds: 0);
        await ExecAsync("UPDATE \"Records\" SET \"AccessKey\" = \"Id\" WHERE \"ScopeId\" = @s AND random() < 0.5", ("s", single));

        log("Primary key and indexes on Records");
        await ExecAsync("ALTER TABLE \"Records\" ADD CONSTRAINT \"PK_Records\" PRIMARY KEY (\"Id\")");
        await ExecAsync("CREATE INDEX \"IX_Records_ScopeId_CreatedAt\" ON \"Records\" (\"ScopeId\", \"CreatedAt\" DESC)");
        await ExecAsync("CREATE INDEX \"IX_Records_AccessKey\" ON \"Records\" (\"AccessKey\")");
        // For lists across scopes: walk the organization's newest records instead of reading every record of every scope
        await ExecAsync("CREATE INDEX \"IX_Records_TenantId_CreatedAt\" ON \"Records\" (\"TenantId\", \"CreatedAt\" DESC)");

        var restricted = await IdsAsync(
            "SELECT \"Id\" FROM \"Records\" WHERE \"ScopeId\" = @s AND \"AccessKey\" IS NOT NULL LIMIT @n", ("s", single), ("n", sizes.SingleGrants));
        var singleGrants = restricted.Select(id => Grant(single, id, roles[0], policies[0]))
            .Concat(restricted.Take(sizes.SingleGrants / 100).Select(id => Grant(single, id, roles[0], policies[7])))
            .ToList();
        log($"Single-record scope: {sizes.SingleRecords:N0} records, {singleGrants.Count:N0} grants");

        // Trees for the recompute (no records)
        var treeScopes = new Dictionary<int, Guid>();
        var recomputeTrees = new List<PerfContainer>();
        var recomputeGrants = new List<PerfGrant>();
        var recomputeEffective = new List<PerfEffectiveGrant>();
        foreach (var size in sizes.TreeSizes)
        {
            var scope = NewId();
            treeScopes[size] = scope;
            var tree = Tree(scope, size, roots: 10);
            var grants = TreeGrants(scope, tree, roles, policies);
            recomputeTrees.AddRange(tree);
            recomputeGrants.AddRange(grants);
            recomputeEffective.AddRange(EffectiveGrantCalculator.Compute(tree, grants));
        }

        log("Containers, grants and effective grants (COPY)");
        await using (var connection = await dataSource.OpenConnectionAsync())
        {
            await BulkCopy.ContainersAsync(connection, bigTree.Concat(crossTrees).Concat(recomputeTrees));
            await BulkCopy.GrantsAsync(connection, bigGrants.Concat(crossGrants).Concat(singleGrants).Concat(recomputeGrants));
            await BulkCopy.EffectiveGrantsAsync(connection,
                bigEffective.Concat(crossEffective).Concat(EffectiveGrantCalculator.ForRecords(singleGrants)).Concat(recomputeEffective));
        }
        log("ANALYZE");
        await ExecAsync("VACUUM ANALYZE");

        // A record the person with role 0 sees, and one they do not
        var visible = bigEffective.Where(e => e.RoleId == roles[0] && allowRead.Contains(e.PolicyId)).Select(e => e.ItemId)
            .Except(bigEffective.Where(e => e.RoleId == roles[0] && denyRead.Contains(e.PolicyId)).Select(e => e.ItemId))
            .ToArray();
        var visibleId = (await IdsAsync("SELECT \"Id\" FROM \"Records\" WHERE \"ScopeId\" = @s AND \"AccessKey\" = ANY(@v) LIMIT 1", ("s", big), ("v", visible)))[0];
        var hiddenId = (await IdsAsync("SELECT \"Id\" FROM \"Records\" WHERE \"ScopeId\" = @s AND \"AccessKey\" <> ALL(@v) LIMIT 1", ("s", big), ("v", visible)))[0];
        var sample = await IdsAsync("SELECT \"Id\" FROM \"Records\" WHERE \"ScopeId\" = @s LIMIT 100000", ("s", big));

        return new Dataset
        {
            Sizes = sizes,
            TenantId = tenant,
            Roles = roles,
            AllowRead = allowRead,
            AllowUpdate = allowUpdate,
            DenyRead = denyRead,
            DenyUpdate = denyUpdate,
            BigScope = big,
            SampleIds = sample.ToArray(),
            VisibleId = visibleId,
            HiddenId = hiddenId,
            BigEffectiveRows = bigEffective.Count,
            CrossScopes = cross,
            SingleScope = single,
            TreeScopes = treeScopes,
        };
    }

    /// <summary>A tree: <paramref name="roots"/> top containers, each later one under a random earlier one, at most six deep.</summary>
    public List<PerfContainer> Tree(Guid scope, int count, int roots)
    {
        var nodes = new List<PerfContainer>(count);
        var depth = new List<int>(count);
        var candidates = new List<int>();
        for (var i = 0; i < count; i++)
        {
            Guid? parent = null;
            var d = 0;
            if (i >= roots)
            {
                var p = candidates[_random.Next(candidates.Count)];
                parent = nodes[p].Id;
                d = depth[p] + 1;
            }
            nodes.Add(new PerfContainer { Id = NewId(), ScopeId = scope, ParentId = parent });
            depth.Add(d);
            if (d < MaxDepth - 1)
                candidates.Add(i);
        }
        return nodes;
    }

    private List<PerfContainer> SmallTree(Guid scope)
    {
        var roots = Enumerable.Range(0, 4).Select(_ => new PerfContainer { Id = NewId(), ScopeId = scope }).ToList();
        var children = roots.SelectMany(r => Enumerable.Range(0, 4).Select(_ => new PerfContainer { Id = NewId(), ScopeId = scope, ParentId = r.Id }));
        return [.. roots, .. children];
    }

    /// <summary>Role 0 has policy 0 on three of the ten top containers; roles 1 to 9 on two each; 200 random Allows; 50 Denies of read deep down (some for role 0); 20 Denies of update for role 0.</summary>
    private List<PerfGrant> BigGrants(Guid scope, List<PerfContainer> tree, Guid[] roles, Guid[] policies)
    {
        var tops = tree.Where(c => c.ParentId is null).ToList();
        var deep = tree.Skip(tops.Count * 20).ToList();
        var grants = new List<PerfGrant>();
        for (var i = 0; i < 3; i++)
            grants.Add(Grant(scope, tops[i].Id, roles[0], policies[0]));
        for (var r = 1; r < 10; r++)
            for (var k = 0; k < 2; k++)
                grants.Add(Grant(scope, tops[_random.Next(tops.Count)].Id, roles[r], policies[1]));
        for (var i = 0; i < 200; i++)
            grants.Add(Grant(scope, tree[_random.Next(tree.Count)].Id, roles[_random.Next(20)], policies[_random.Next(6)]));
        for (var i = 0; i < 50; i++)
            grants.Add(Grant(scope, deep[_random.Next(deep.Count)].Id, roles[_random.Next(10)], policies[7]));
        for (var i = 0; i < 20; i++)
            grants.Add(Grant(scope, tree[_random.Next(tree.Count)].Id, roles[0], policies[9]));
        return Distinct(grants);
    }

    /// <summary>Role 0 has policy 0 on two top containers and a Deny of read on a child of the first; roles 1 and 2 one top each.</summary>
    private List<PerfGrant> SmallGrants(Guid scope, List<PerfContainer> tree, Guid[] roles, Guid[] policies) =>
    [
        Grant(scope, tree[0].Id, roles[0], policies[0]),
        Grant(scope, tree[1].Id, roles[0], policies[0]),
        Grant(scope, tree.First(c => c.ParentId == tree[0].Id).Id, roles[0], policies[7]),
        Grant(scope, tree[2].Id, roles[1], policies[1]),
        Grant(scope, tree[3].Id, roles[2], policies[2]),
    ];

    /// <summary>Each top container: roles 0 to 2 with policy 0; 2% of containers an Allow; 0.5% a Deny.</summary>
    public List<PerfGrant> TreeGrants(Guid scope, List<PerfContainer> tree, Guid[] roles, Guid[] policies)
    {
        var grants = new List<PerfGrant>();
        foreach (var top in tree.Where(c => c.ParentId is null))
            for (var r = 0; r < 3; r++)
                grants.Add(Grant(scope, top.Id, roles[r], policies[0]));
        foreach (var c in tree)
        {
            var roll = _random.NextDouble();
            if (roll < 0.02)
                grants.Add(Grant(scope, c.Id, roles[_random.Next(20)], policies[_random.Next(6)]));
            else if (roll < 0.025)
                grants.Add(Grant(scope, c.Id, roles[_random.Next(10)], policies[7]));
        }
        return Distinct(grants);
    }

    private static List<PerfGrant> Distinct(List<PerfGrant> grants) =>
        grants.DistinctBy(g => (g.ItemId, g.RoleId, g.PolicyId)).ToList();

    public static PerfGrant Grant(Guid scope, Guid item, Guid role, Guid policy) =>
        new() { Id = NewId(), ScopeId = scope, ItemId = item, RoleId = role, PolicyId = policy };

    public static Guid NewId() => UUIDNext.Uuid.NewDatabaseFriendly(UUIDNext.Database.PostgreSql);

    /// <summary>Inserts records in chunks of a million: a random container as access key, or none for <paramref name="nullShare"/> of them.</summary>
    private async Task InsertRecordsAsync(Guid tenant, Guid scope, Guid[] keys, int count, double nullShare, int offsetSeconds)
    {
        const int chunk = 1_000_000;
        for (var from = 0; from < count; from += chunk)
        {
            var to = Math.Min(count, from + chunk);
            await ExecAsync(
                """
                INSERT INTO "Records" ("Id", "TenantId", "ScopeId", "AccessKey", "Title", "Priority", "CreatedAt")
                SELECT gen_random_uuid(), @t, @s,
                       CASE WHEN cardinality(@k) = 0 OR random() < @n THEN NULL ELSE (@k)[1 + floor(random() * cardinality(@k))::int] END,
                       'Record ' || g, 1 + floor(random() * 5)::int, @start - make_interval(secs => g * 10 + @o)
                FROM generate_series(@from, @to - 1) AS g
                """,
                ("t", tenant), ("s", scope), ("k", keys), ("n", nullShare), ("start", Start), ("o", offsetSeconds), ("from", from), ("to", to));
            if (count > chunk)
                log($"  {to:N0} of {count:N0} records");
        }
    }

    private async Task ExecAsync(string sql, params (string Name, object Value)[] parameters)
    {
        await using var command = dataSource.CreateCommand(sql);
        command.CommandTimeout = 0;
        foreach (var (name, value) in parameters)
            command.Parameters.Add(Parameter(name, value));
        await command.ExecuteNonQueryAsync();
    }

    private async Task<List<Guid>> IdsAsync(string sql, params (string Name, object Value)[] parameters)
    {
        await using var command = dataSource.CreateCommand(sql);
        command.CommandTimeout = 0;
        foreach (var (name, value) in parameters)
            command.Parameters.Add(Parameter(name, value));
        var ids = new List<Guid>();
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
            ids.Add(reader.GetGuid(0));
        return ids;
    }

    private static NpgsqlParameter Parameter(string name, object value) => value switch
    {
        Guid[] ids => new NpgsqlParameter(name, NpgsqlDbType.Array | NpgsqlDbType.Uuid) { Value = ids },
        Guid id => new NpgsqlParameter(name, NpgsqlDbType.Uuid) { Value = id },
        DateTime at => new NpgsqlParameter(name, NpgsqlDbType.TimestampTz) { Value = at },
        double d => new NpgsqlParameter(name, NpgsqlDbType.Double) { Value = d },
        int i => new NpgsqlParameter(name, NpgsqlDbType.Integer) { Value = i },
        _ => new NpgsqlParameter(name, value),
    };
}
