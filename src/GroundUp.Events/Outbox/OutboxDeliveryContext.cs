namespace GroundUp.Events.Outbox;

/// <summary>The delivery about to be attempted (<see cref="IOutboxDeliveryFilter"/>).</summary>
/// <param name="EventId">The event's id.</param>
/// <param name="EventType">The event type's stable name.</param>
/// <param name="Listener">The listener type's stable name.</param>
/// <param name="Attempt">This attempt's number, from 1.</param>
public sealed record OutboxDeliveryContext(Guid EventId, string EventType, string Listener, int Attempt);