using System.Text.Json.Serialization;

namespace GroundUp.Events;

/// <summary>
/// Published when an entity is updated. Carries the updated entity data, and the fields that changed with their old
/// and new values (GU-125) when the publisher worked them out (<see cref="EntityChanges.Between"/>).
/// </summary>
/// <typeparam name="T">The type of the updated entity or DTO.</typeparam>
public record EntityUpdatedEvent<T> : BaseEvent, IEntityEvent
{
    /// <summary>
    /// The updated entity data.
    /// </summary>
    public required T Entity { get; init; }

    /// <summary>The changed fields (empty when nothing changed, or the publisher did not say).</summary>
    public IReadOnlyList<FieldChange> Changes { get; init; } = [];

    /// <inheritdoc />
    [JsonIgnore]
    public string RecordType => EventRecords.TypeName(typeof(T));

    /// <inheritdoc />
    [JsonIgnore]
    public string? RecordId => EventRecords.IdOf(Entity);

    /// <inheritdoc />
    public string? RecordLabel { get; init; }
}