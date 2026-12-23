using GroundUp.Events.Outbox;

namespace GroundUp.Data.Postgres.Outbox;

/// <summary>
/// A stored event (GU-125), the row of <c>{Module}OutboxEvents</c>. Not a tenant entity: the worker reads every
/// organization's events, and the events API filters by organization itself.
/// </summary>
public sealed class OutboxEvent
{
    /// <summary>The event's id.</summary>
    public Guid Id { get; set; }

    /// <summary>The event type's stable name.</summary>
    public string Type { get; set; } = string.Empty;

    /// <summary>The organization, or null for a system event.</summary>
    public Guid? TenantId { get; set; }

    /// <summary>Who caused it, or null.</summary>
    public Guid? UserId { get; set; }

    /// <summary>Who caused it, by name at the time (GU-39), or null.</summary>
    public string? UserName { get; set; }

    /// <summary>The correlation ID of the request or run that published it.</summary>
    public string? CorrelationId { get; set; }

    /// <summary>The W3C trace parent of the publish.</summary>
    public string? TraceParent { get; set; }

    /// <summary>When it happened (UTC).</summary>
    public DateTime OccurredAt { get; set; }

    /// <summary>The kind of record it is about, or null.</summary>
    public string? RecordType { get; set; }

    /// <summary>The record's id, or null.</summary>
    public string? RecordId { get; set; }

    /// <summary>The record's label (<c>WEB-12</c>), or null.</summary>
    public string? RecordLabel { get; set; }

    /// <summary>The record's scope when it is of a secured type (GU-40), or null.</summary>
    public Guid? AccessScopeId { get; set; }

    /// <summary>The record's access key at the time (GU-40), or null.</summary>
    public Guid? AccessKey { get; set; }

    /// <summary>The event as JSON (jsonb).</summary>
    public string Content { get; set; } = "{}";

    /// <summary>Where it is.</summary>
    public OutboxEventStatus Status { get; set; }

    /// <summary>When it became Delivered (the retention counts from here), or null.</summary>
    public DateTime? CompletedAt { get; set; }

    /// <summary>One per durable listener.</summary>
    public List<OutboxDelivery> Deliveries { get; set; } = [];
}