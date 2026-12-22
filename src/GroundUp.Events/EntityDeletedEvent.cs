using System.Text.Json.Serialization;

namespace GroundUp.Events;

/// <summary>
/// Published when an entity is deleted. Carries the deleted entity's identifier.
/// </summary>
/// <typeparam name="T">The type parameter for consistency with other lifecycle events.</typeparam>
public record EntityDeletedEvent<T> : BaseEvent, IEntityEvent
{
    /// <summary>
    /// The unique identifier of the deleted entity.
    /// </summary>
    public required Guid EntityId { get; init; }

    /// <inheritdoc />
    [JsonIgnore]
    public string RecordType => EventRecords.TypeName(typeof(T));

    /// <inheritdoc />
    [JsonIgnore]
    public string? RecordId => EntityId.ToString();

    /// <inheritdoc />
    public string? RecordLabel { get; init; }
}