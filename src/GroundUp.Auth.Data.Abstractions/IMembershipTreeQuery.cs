namespace GroundUp.Auth.Data.Abstractions;

/// <summary>
/// Provider-specific membership queries (GU-105 design §4.3, G11): the tree under a membership in one
/// recursive query, and row locks for the cascade and the assignment check. The implementation lives
/// in the data project.
/// </summary>
public interface IMembershipTreeQuery
{
    /// <summary>The most levels a subtree walk follows; deeper rows are not returned.</summary>
    public const int MaxDepth = 32;

    /// <summary>
    /// The membership and every membership below it (through <c>ParentMembershipId</c>), top down.
    /// Empty when the membership does not exist or is not the user's.
    /// </summary>
    /// <param name="userId">The user the membership must belong to.</param>
    /// <param name="membershipId">The top membership.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task<List<Guid>> GetSubtreeIdsAsync(Guid userId, Guid membershipId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Locks the membership rows until the current transaction ends (<c>SELECT … FOR UPDATE</c>), in
    /// the order given (top down, so the cascade and an assignment check lock in the same order). Call
    /// inside a transaction.
    /// </summary>
    /// <param name="membershipIds">The memberships to lock.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The ids that exist (and are now locked).</returns>
    Task<List<Guid>> LockAsync(IReadOnlyList<Guid> membershipIds, CancellationToken cancellationToken = default);
}
