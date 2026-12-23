using GroundUp.Core.Security;
using GroundUp.Security.Core.Entities;

namespace GroundUp.Security.Repositories;

/// <summary>
/// The effective grants of items (GU-40, D5, D6, design E4): a container's are its own grants and those of every
/// container above it; a record with single-record grants has its own only. The same role and policy granted on a
/// container and above it gives one row, from the nearest. Denies are rows like Allows: the filter makes them win.
/// Pure, so the recompute and the tests use the same rule.
/// </summary>
public static class EffectiveGrantCalculator
{
    /// <summary>
    /// The rows of the subtrees under <paramref name="roots"/> (each root and everything below it), from the scope's
    /// whole <paramref name="tree"/> and its <paramref name="grants"/>. A root no longer in the tree gives no rows.
    /// </summary>
    /// <exception cref="InvalidOperationException">The tree has a loop.</exception>
    public static List<EffectiveGrant> ForSubtrees(
        IReadOnlyCollection<ContainerNode> tree, IReadOnlyCollection<AccessGrant> grants, IEnumerable<Guid> roots)
    {
        ArgumentNullException.ThrowIfNull(tree);
        ArgumentNullException.ThrowIfNull(grants);
        ArgumentNullException.ThrowIfNull(roots);
        var byId = tree.ToDictionary(c => c.Id);
        var children = tree.Where(c => c.ParentId is not null).ToLookup(c => c.ParentId!.Value);
        var own = grants.ToLookup(g => g.ItemId);
        var rows = new List<EffectiveGrant>();
        var visited = new HashSet<Guid>();

        foreach (var root in TopmostOf(byId, roots))
        {
            var stack = new Stack<(Guid Id, AccessGrant[] Inherited)>();
            stack.Push((root, Inherited(byId, own, root)));
            while (stack.Count > 0)
            {
                var (id, inherited) = stack.Pop();
                if (!visited.Add(id))
                {
                    throw new InvalidOperationException("The container tree has a loop.");
                }

                var all = Merge(inherited, own[id]);
                rows.AddRange(all.Select(g => Row(id, g)));
                foreach (var child in children[id])
                {
                    stack.Push((child.Id, all));
                }
            }
        }

        return rows;
    }

    /// <summary>The ids of the subtrees under <paramref name="roots"/>, each root included (also one no longer in the tree).</summary>
    public static HashSet<Guid> SubtreeIds(IReadOnlyCollection<ContainerNode> tree, IEnumerable<Guid> roots)
    {
        var children = tree.Where(c => c.ParentId is not null).ToLookup(c => c.ParentId!.Value);
        var ids = new HashSet<Guid>();
        var stack = new Stack<Guid>(roots);
        while (stack.Count > 0)
        {
            var id = stack.Pop();
            if (!ids.Add(id))
            {
                continue;
            }

            foreach (var child in children[id])
            {
                stack.Push(child.Id);
            }
        }

        return ids;
    }

    /// <summary>Single-record grants: each grant is its record's only effective grant.</summary>
    public static List<EffectiveGrant> ForRecords(IEnumerable<AccessGrant> grants)
    {
        ArgumentNullException.ThrowIfNull(grants);
        return grants
            .GroupBy(g => (g.ItemId, g.RoleId, g.PolicyId))
            .Select(g => Row(g.Key.ItemId, g.First()))
            .ToList();
    }

    /// <summary>The roots that are not below another root, and are in the tree.</summary>
    private static IEnumerable<Guid> TopmostOf(Dictionary<Guid, ContainerNode> byId, IEnumerable<Guid> roots)
    {
        var set = roots.Where(byId.ContainsKey).ToHashSet();
        return set.Where(root => !Ancestors(byId, root).Any(set.Contains));
    }

    /// <summary>The grants of the containers above <paramref name="id"/>, nearest last (so it wins in <see cref="Merge"/>).</summary>
    private static AccessGrant[] Inherited(Dictionary<Guid, ContainerNode> byId, ILookup<Guid, AccessGrant> own, Guid id)
    {
        var inherited = Array.Empty<AccessGrant>();
        foreach (var ancestor in Enumerable.Reverse(Ancestors(byId, id)))
        {
            inherited = Merge(inherited, own[ancestor]);
        }

        return inherited;
    }

    private static List<Guid> Ancestors(Dictionary<Guid, ContainerNode> byId, Guid id)
    {
        var ancestors = new List<Guid>();
        var seen = new HashSet<Guid> { id };
        for (var parent = byId[id].ParentId; parent is Guid p && byId.TryGetValue(p, out var node); parent = node.ParentId)
        {
            if (!seen.Add(p))
            {
                throw new InvalidOperationException("The container tree has a loop.");
            }

            ancestors.Add(p);
        }

        return ancestors;
    }

    private static AccessGrant[] Merge(AccessGrant[] inherited, IEnumerable<AccessGrant> own)
    {
        var mine = own as ICollection<AccessGrant> ?? own.ToList();
        if (mine.Count == 0)
        {
            return inherited;
        }

        var merged = new Dictionary<(Guid, Guid), AccessGrant>(inherited.Length + mine.Count);
        foreach (var g in inherited)
        {
            merged[(g.RoleId, g.PolicyId)] = g;
        }

        foreach (var g in mine)
        {
            merged[(g.RoleId, g.PolicyId)] = g;
        }

        return merged.Values.ToArray();
    }

    private static EffectiveGrant Row(Guid itemId, AccessGrant g) => new()
    {
        ItemId = itemId,
        PairKey = AccessPairKey.Of(g.ScopeId, g.RoleId),
        PolicyId = g.PolicyId,
        SourceItemId = g.ItemId,
        ScopeId = g.ScopeId,
        RoleId = g.RoleId,
    };
}
