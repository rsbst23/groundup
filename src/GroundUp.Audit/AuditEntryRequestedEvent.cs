using System.Text.Json;
using GroundUp.Events;

namespace GroundUp.Audit;

/// <summary>
/// A manual audit entry on its way to the log (GU-39), published by <c>IAuditService.LogAsync</c> and written by the
/// audit module's listener. An event, so inside a unit of work it is stored with the change and written only if the
/// change is; it shows on the Events page with its record.
/// </summary>
public sealed record AuditEntryRequestedEvent : BaseEvent, IEntityEvent
{
    /// <summary>What happened, a short stable name.</summary>
    public required string Action { get; init; }

    /// <summary>A sentence, without the person.</summary>
    public required string Description { get; init; }

    /// <inheritdoc />
    public required string RecordType { get; init; }

    /// <inheritdoc />
    public string? RecordId { get; init; }

    /// <inheritdoc />
    public string? RecordLabel { get; init; }

    /// <summary>Values to keep with it, or null.</summary>
    public JsonElement? Details { get; init; }
}