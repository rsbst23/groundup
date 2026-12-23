namespace GroundUp.Events.Outbox;

/// <summary>A delivery the worker has taken (and locked), with what it needs from its event (GU-125).</summary>
/// <param name="DeliveryId">The delivery's id.</param>
/// <param name="EventId">The event's id.</param>
/// <param name="Listener">The listener type's stable name (<see cref="EventTypeNames"/>).</param>
/// <param name="Attempts">The attempts made before this one.</param>
/// <param name="Type">The event type's stable name.</param>
/// <param name="TenantId">The event's organization, or null.</param>
/// <param name="UserId">The event's user, or null.</param>
/// <param name="CorrelationId">The event's correlation ID, or null.</param>
/// <param name="TraceParent">The event's trace parent, or null.</param>
/// <param name="Content">The event as JSON.</param>
/// <param name="UserName">The event's user by name, or null (GU-39).</param>
/// <param name="OccurredAt">When the event happened (UTC), or null.</param>
/// <param name="AccessScopeId">The scope of the event's record when it is of a secured type (GU-40), or null.</param>
/// <param name="AccessKey">That record's access key at the time, or null.</param>
public sealed record OutboxClaim(
    Guid DeliveryId,
    Guid EventId,
    string Listener,
    int Attempts,
    string Type,
    Guid? TenantId,
    Guid? UserId,
    string? CorrelationId,
    string? TraceParent,
    string Content,
    string? UserName = null,
    DateTime? OccurredAt = null,
    Guid? AccessScopeId = null,
    Guid? AccessKey = null);