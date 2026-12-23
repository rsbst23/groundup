namespace GroundUp.Security.Core;

/// <summary>
/// Rewrites the effective grants of items after their grants changed (GU-40, D6): a container and everything below it,
/// or records with single-record grants. In the caller's transaction when there is one; serialized per scope.
/// Container changes (added, moved, deleted) are recomputed on save without calling this.
/// </summary>
public interface IAccessRecompute
{
    /// <summary>Recomputes <paramref name="itemIds"/> (containers or records of <paramref name="itemType"/>) of <paramref name="scopeId"/>.</summary>
    Task RecomputeAsync(Guid scopeId, string itemType, IReadOnlyCollection<Guid> itemIds, CancellationToken cancellationToken = default);
}
