using GroundUp.Events.Outbox;

namespace GroundUp.Data.Postgres.Outbox;

/// <summary>One listener's delivery of a stored event (GU-125), the row of <c>{Module}OutboxDeliveries</c>.</summary>
public sealed class OutboxDelivery
{
    /// <summary>The delivery's id.</summary>
    public Guid Id { get; set; }

    /// <summary>The event's id.</summary>
    public Guid EventId { get; set; }

    /// <summary>The listener type's stable name.</summary>
    public string Listener { get; set; } = string.Empty;

    /// <summary>Where it is.</summary>
    public OutboxDeliveryStatus Status { get; set; }

    /// <summary>The attempts made.</summary>
    public int Attempts { get; set; }

    /// <summary>When it is due (UTC).</summary>
    public DateTime NextAttemptAt { get; set; }

    /// <summary>Until when a worker holds it, or null.</summary>
    public DateTime? LockedUntil { get; set; }

    /// <summary>The last failure: the exception's type and message (no stack trace).</summary>
    public string? LastError { get; set; }

    /// <summary>When the listener succeeded, or null.</summary>
    public DateTime? DeliveredAt { get; set; }
}