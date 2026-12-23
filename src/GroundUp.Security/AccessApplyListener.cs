using GroundUp.Events;
using GroundUp.Security.Core;
using GroundUp.Security.Events;

namespace GroundUp.Security;

/// <summary>
/// Applies a scope's waiting grant changes in the background (GU-40, D7, P7): marks them Applying (committed, so the page
/// shows it), then recomputes each changed item and everything below it and marks them Applied, in one transaction. A
/// failed run leaves them Applying; the outbox retries it, and a retry takes them again. Recomputes of a scope are
/// serialized, so overlapping runs do not interleave.
/// </summary>
public sealed class AccessApplyListener : IDurableEventHandler<AccessApplyRequestedEvent>
{
    private readonly IAccessGrantRepository _grants;
    private readonly IAccessGrantUnitOfWork _unitOfWork;
    private readonly IAccessRecompute _recompute;

    /// <summary>Initializes a new instance of the <see cref="AccessApplyListener"/> class.</summary>
    public AccessApplyListener(IAccessGrantRepository grants, IAccessGrantUnitOfWork unitOfWork, IAccessRecompute recompute)
    {
        _grants = grants;
        _unitOfWork = unitOfWork;
        _recompute = recompute;
    }

    /// <inheritdoc />
    public async Task HandleAsync(AccessApplyRequestedEvent @event, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(@event);
        var taken = await _grants.TakePendingAsync(@event.ScopeId, cancellationToken);
        if (!taken.Success)
            throw new InvalidOperationException($"The waiting grant changes could not be taken: {taken.Message}");
        if (taken.Data is not { Count: > 0 } changes)
            return;

        var result = await _unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            foreach (var type in changes.GroupBy(c => c.ItemType))
            {
                await _recompute.RecomputeAsync(@event.ScopeId, type.Key, type.Select(c => c.RootItemId).Distinct().ToList(), ct);
            }

            await _grants.MarkAppliedAsync(changes.Select(c => c.Id).ToList(), ct);
        }, cancellationToken);
        if (!result.Success)
            throw new InvalidOperationException($"The waiting grant changes could not be applied: {result.Message}");
    }
}
