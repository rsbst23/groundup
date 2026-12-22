namespace GroundUp.Events;

/// <summary>
/// An event about one record (GU-125): the outbox stores which, so the Events page and the audit log can show and
/// filter by it.
/// </summary>
public interface IEntityEvent : IEvent
{
    /// <summary>The kind of record: the DTO's type name without <c>Dto</c> (<c>Issue</c>).</summary>
    string RecordType { get; }

    /// <summary>The record's id, or null when the DTO has no <c>Id</c>.</summary>
    string? RecordId { get; }

    /// <summary>A label people know the record by, set by the publisher (<c>WEB-12</c>), or null.</summary>
    string? RecordLabel { get; }
}
