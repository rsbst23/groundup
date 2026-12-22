using System.Text.Json;

namespace GroundUp.Events.Outbox;

/// <summary>A stored event with its content and each listener's delivery (GU-125).</summary>
/// <param name="Event">The event.</param>
/// <param name="Content">The event as it was published, as JSON.</param>
/// <param name="Deliveries">One per durable listener.</param>
public sealed record OutboxEventDetailDto(OutboxEventDto Event, JsonElement Content, IReadOnlyList<OutboxDeliveryDto> Deliveries);