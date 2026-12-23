namespace GroundUp.Audit.Data.Postgres;

/// <summary>A row of <c>AuditEntries</c> (GU-39). Not a tenant entity: the audit service filters by organization itself.</summary>
public sealed class AuditEntry
{
    /// <summary>The entry's id (UUID v7).</summary>
    public Guid Id { get; set; }

    /// <summary>The event it was written from; unique.</summary>
    public Guid EventId { get; set; }

    /// <summary>The organization, or null for the system's own.</summary>
    public Guid? TenantId { get; set; }

    /// <summary>Who, or null.</summary>
    public Guid? UserId { get; set; }

    /// <summary>Their name at the time, or null.</summary>
    public string? UserName { get; set; }

    /// <summary>When (UTC).</summary>
    public DateTime OccurredAt { get; set; }

    /// <summary>The correlation ID of the request.</summary>
    public string? CorrelationId { get; set; }

    /// <summary>The kind of record, or null.</summary>
    public string? RecordType { get; set; }

    /// <summary>The record's id, or null.</summary>
    public string? RecordId { get; set; }

    /// <summary>The record's label at the time, or null.</summary>
    public string? RecordLabel { get; set; }

    /// <summary>What happened.</summary>
    public string Action { get; set; } = string.Empty;

    /// <summary>A sentence for a manual or framework entry, or null.</summary>
    public string? Description { get; set; }

    /// <summary>The values as JSON (jsonb), or null.</summary>
    public string? Values { get; set; }

    /// <summary>The record's scope when it is of a secured type (GU-40), or null.</summary>
    public Guid? AccessScopeId { get; set; }

    /// <summary>The record's access key at the time (GU-40), or null.</summary>
    public Guid? AccessKey { get; set; }
}