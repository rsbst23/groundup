using GroundUp.Security.Performance.Model;

namespace GroundUp.Security.Performance;

/// <summary>
/// The recompute of design E4, in C#: an item's effective grants are its own and those of every container above it.
/// The same role and policy granted on an item and above it gives one row, from the nearest source.
/// </summary>
public static class EffectiveGrantCalculator
{
    /// <summary>Computes the rows of the whole tree, or of the subtree under <paramref name="subtreeRoot"/>.</summary>
    public static List<PerfEffectiveGrant> Compute(
        IReadOnlyList<PerfContainer> tree, IReadOnlyList<PerfGrant> grants, Guid? subtreeRoot = null)
    {
        var byId = tree.ToDictionary(c => c.Id);
        var children = tree.Where(c => c.ParentId is not null).ToLookup(c => c.ParentId!.Value);
        var own = grants.ToLookup(g => g.ItemId);
        var rows = new List<PerfEffectiveGrant>();
        var stack = new Stack<(Guid Id, PerfGrant[] Inherited)>();

        if (subtreeRoot is Guid root)
        {
            var path = new List<Guid>();
            var seen = new HashSet<Guid> { root };
            for (var parent = byId[root].ParentId; parent is Guid p; parent = byId[p].ParentId)
            {
                if (!seen.Add(p))
                    throw new InvalidOperationException("The container tree has a loop.");
                path.Add(p);
            }
            path.Reverse();
            var inherited = Array.Empty<PerfGrant>();
            foreach (var ancestor in path)
                inherited = Merge(inherited, own[ancestor]);
            stack.Push((root, inherited));
        }
        else
        {
            foreach (var top in tree.Where(c => c.ParentId is null))
                stack.Push((top.Id, Array.Empty<PerfGrant>()));
        }

        var visited = new HashSet<Guid>();
        while (stack.Count > 0)
        {
            var (id, inherited) = stack.Pop();
            if (!visited.Add(id))
                throw new InvalidOperationException("The container tree has a loop.");
            var all = Merge(inherited, own[id]);
            foreach (var g in all)
                rows.Add(Row(id, g));
            foreach (var child in children[id])
                stack.Push((child.Id, all));
        }
        return rows;
    }

    /// <summary>Single-record grants: each grant is the record's only effective grant.</summary>
    public static IEnumerable<PerfEffectiveGrant> ForRecords(IEnumerable<PerfGrant> grants) =>
        grants.Select(g => Row(g.ItemId, g));

    private static PerfGrant[] Merge(PerfGrant[] inherited, IEnumerable<PerfGrant> own)
    {
        var mine = own as ICollection<PerfGrant> ?? own.ToList();
        if (mine.Count == 0)
            return inherited;
        var merged = new Dictionary<(Guid, Guid), PerfGrant>(inherited.Length + mine.Count);
        foreach (var g in inherited)
            merged[(g.RoleId, g.PolicyId)] = g;
        foreach (var g in mine)
            merged[(g.RoleId, g.PolicyId)] = g;
        return merged.Values.ToArray();
    }

    private static PerfEffectiveGrant Row(Guid itemId, PerfGrant g) => new()
    {
        ItemId = itemId,
        PairKey = PairKeys.Of(g.ScopeId, g.RoleId),
        PolicyId = g.PolicyId,
        SourceItemId = g.ItemId,
        ScopeId = g.ScopeId,
        RoleId = g.RoleId,
    };
}
