namespace GroundUp.Events.Outbox;

/// <summary>Where a stored event is (GU-125).</summary>
public enum OutboxEventStatus
{
    /// <summary>At least one listener has not had it yet.</summary>
    Waiting = 0,

    /// <summary>Every listener had it (or it has none, or the failed ones were dismissed).</summary>
    Delivered = 1,

    /// <summary>A listener failed every attempt; retry or dismiss it.</summary>
    Failed = 2,
}