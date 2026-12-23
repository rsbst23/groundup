namespace GroundUp.Events.Outbox;

/// <summary>An event as the outbox stores it (GU-125).</summary>
/// <param name="EventId">The event's id, the row's key.</param>
/// <param name="Type">The event type's stable name (<see cref="EventTypeNames"/>).</param>
/// <param name="TenantId">The organization it happened in, or null for a system event.</param>
/// <param name="UserId">Who caused it, or null.</param>
/// <param name="CorrelationId">The correlation ID of the request or run that published it.</param>
/// <param name="TraceParent">The W3C trace parent of the publish, so the delivery's span links to it.</param>
/// <param name="OccurredAt">When it happened (UTC).</param>
/// <param name="RecordType">The kind of record it is about (<see cref="IEntityEvent"/>), or null.</param>
/// <param name="RecordId">The record's id, or null.</param>
/// <param name="RecordLabel">The record's label (<c>WEB-12</c>), or null.</param>
/// <param name="Content">The event as JSON (<see cref="EventJson"/>).</param>
/// <param name="UserName">Who caused it, by name at the time (GU-39), or null.</param>
/// <param name="AccessScopeId">The scope of the event's record when it is of a secured type (GU-40), or null.</param>
/// <param name="AccessKey">That record's access key at the time, or null.</param>
public sealed record OutboxEventRecord(
    Guid EventId,
    string Type,
    Guid? TenantId,
    Guid? UserId,
    string? CorrelationId,
    string? TraceParent,
    DateTime OccurredAt,
    string? RecordType,
    string? RecordId,
    string? RecordLabel,
    string Content,
    string? UserName = null,
    Guid? AccessScopeId = null,
    Guid? AccessKey = null);