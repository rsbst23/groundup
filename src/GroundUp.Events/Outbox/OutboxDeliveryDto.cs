namespace GroundUp.Events.Outbox;

/// <summary>One listener's delivery of a stored event (GU-125).</summary>
/// <param name="Id">The delivery's id.</param>
/// <param name="Listener">The listener type's stable name.</param>
/// <param name="Status">Where it is.</param>
/// <param name="Attempts">The attempts made.</param>
/// <param name="NextAttemptAt">When it is due, while Waiting.</param>
/// <param name="LastError">The last failure's type and message, or null.</param>
/// <param name="DeliveredAt">When the listener succeeded, or null.</param>
public sealed record OutboxDeliveryDto(
    Guid Id,
    string Listener,
    OutboxDeliveryStatus Status,
    int Attempts,
    DateTime NextAttemptAt,
    string? LastError,
    DateTime? DeliveredAt);