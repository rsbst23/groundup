namespace GroundUp.Events;

/// <summary>
/// What a listener knows about the event it handles beyond its content (GU-39): who caused it, by id and by name as
/// it was, the organization, the correlation ID and when. The same whether the outbox worker delivers it or it runs in
/// the request (the outbox off). The audit module writes its entries from it.
/// </summary>
public interface IEventDeliveryContext
{
    /// <summary>The event being delivered, or null outside a delivery.</summary>
    EventDeliveryInfo? Current { get; }
}