namespace GroundUp.Events;

/// <summary>The <see cref="IEventDeliveryContext"/> over <see cref="EventDelivery"/> (a singleton).</summary>
public sealed class EventDeliveryContext : IEventDeliveryContext
{
    /// <inheritdoc />
    public EventDeliveryInfo? Current => EventDelivery.Current;
}