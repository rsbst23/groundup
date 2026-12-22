namespace GroundUp.Events.Outbox;

/// <summary>Where one listener's delivery of an event is (GU-125).</summary>
public enum OutboxDeliveryStatus
{
    /// <summary>Not delivered yet; tried at its next attempt time.</summary>
    Waiting = 0,

    /// <summary>The listener succeeded; it is never called again for this event.</summary>
    Delivered = 1,

    /// <summary>Every attempt failed.</summary>
    Failed = 2,

    /// <summary>Failed, then dismissed by someone allowed to retry events.</summary>
    Dismissed = 3,
}