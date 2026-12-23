namespace GroundUp.Security.Performance;

/// <summary>The sizes asked for on the command line.</summary>
public sealed record Sizes(
    int BigRecords, int BigContainers, int CrossScopes, int CrossRecordsPerScope, int SingleRecords, int SingleGrants, int[] TreeSizes);

/// <summary>The ids the measurements need, from <see cref="DataBuilder"/>.</summary>
public sealed class Dataset
{
    public required Sizes Sizes { get; init; }
    public required Guid TenantId { get; init; }
    public required Guid[] Roles { get; init; }
    /// <summary>Policies that allow read.</summary>
    public required Guid[] AllowRead { get; init; }
    /// <summary>Policies that allow update (they allow read too).</summary>
    public required Guid[] AllowUpdate { get; init; }
    /// <summary>Policies that deny read.</summary>
    public required Guid[] DenyRead { get; init; }
    /// <summary>Policies that deny update, or read (what cannot be read cannot be updated).</summary>
    public required Guid[] DenyUpdate { get; init; }

    /// <summary>One scope with millions of records in a tree of containers (a Discover case).</summary>
    public required Guid BigScope { get; init; }
    public required Guid[] SampleIds { get; init; }
    public required Guid VisibleId { get; init; }
    public required Guid HiddenId { get; init; }
    public required int BigEffectiveRows { get; init; }

    /// <summary>Many small scopes (Project Tracker's projects, for a list across them).</summary>
    public required Guid[] CrossScopes { get; init; }

    /// <summary>One scope with single-record grants and no containers.</summary>
    public required Guid SingleScope { get; init; }

    /// <summary>Scopes with only a container tree, for the recompute, by size.</summary>
    public required IReadOnlyDictionary<int, Guid> TreeScopes { get; init; }

    public Guid[] PairsFor(Guid scopeId, int roleCount) =>
        Roles.Take(roleCount).Select(r => PairKeys.Of(scopeId, r)).ToArray();
}
