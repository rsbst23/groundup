namespace GroundUp.Events.Outbox;

/// <summary>A stored event in a list (GU-125), without its content.</summary>
/// <param name="Id">The event's id.</param>
/// <param name="Module">The outbox it is in (<c>ProjectTracker</c>, <c>Auth</c>).</param>
/// <param name="Type">The event type's stable name.</param>
/// <param name="TenantId">The organization, or null for a system event.</param>
/// <param name="UserId">Who caused it, or null.</param>
/// <param name="CorrelationId">The correlation ID of the request that published it.</param>
/// <param name="OccurredAt">When it happened (UTC).</param>
/// <param name="RecordType">The kind of record, or null.</param>
/// <param name="RecordId">The record's id, or null.</param>
/// <param name="RecordLabel">The record's label (<c>WEB-12</c>), or null.</param>
/// <param name="Status">Where it is.</param>
/// <param name="CompletedAt">When it became Delivered, or null.</param>
/// <param name="Listeners">How many durable listeners it has.</param>
/// <param name="Attempts">The delivery attempts so far, over all its listeners.</param>
/// <param name="UserName">Who caused it, by name at the time (GU-39), or null.</param>
/// <param name="AccessScopeId">The scope of the event's record when it is of a secured type (GU-40), or null.</param>
/// <param name="AccessKey">That record's access key at the time, or null.</param>
public sealed record OutboxEventDto(
    Guid Id,
    string Module,
    string Type,
    Guid? TenantId,
    Guid? UserId,
    string? CorrelationId,
    DateTime OccurredAt,
    string? RecordType,
    string? RecordId,
    string? RecordLabel,
    OutboxEventStatus Status,
    DateTime? CompletedAt,
    int Listeners,
    int Attempts,
    string? UserName = null,
    Guid? AccessScopeId = null,
    Guid? AccessKey = null);