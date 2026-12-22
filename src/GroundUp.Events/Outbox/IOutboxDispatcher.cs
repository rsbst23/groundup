namespace GroundUp.Events.Outbox;

/// <summary>The outbox worker's rounds (GU-125), for a host that runs them itself (tests, <see cref="OutboxOptions.RunInBackground"/> false).</summary>
public interface IOutboxDispatcher
{
    /// <summary>One round: takes the due deliveries of every outbox (a batch each), delivers them and records the results. Nothing while paused.</summary>
    Task<OutboxRound> DeliverDueAsync(CancellationToken cancellationToken = default);

    /// <summary>Deletes Delivered events older than the retention from every outbox; returns how many.</summary>
    Task<int> DeleteExpiredAsync(CancellationToken cancellationToken = default);
}