using System.Text.Json.Serialization;

namespace GroundUp.Events;

/// <summary>
/// Published when an entity is updated. Carries the updated entity data.
/// </summary>
/// <typeparam name="T">The type of the updated entity or DTO.</typeparam>
public record EntityUpdatedEvent<T> : BaseEvent, IEntityEvent
{
    /// <summary>
    /// The updated entity data.
    /// </summary>
    public required T Entity { get; init; }

    /// <inheritdoc />
    [JsonIgnore]
    public string RecordType => EventRecords.TypeName(typeof(T));

    /// <inheritdoc />
    [JsonIgnore]
    public string? RecordId => EventRecords.IdOf(Entity);

    /// <inheritdoc />
    public string? RecordLabel { get; init; }
}