namespace GroundUp.Events.Outbox;

/// <summary>
/// Runs before each outbox delivery (GU-125), in the delivery's scope. Throwing fails the attempt as if the listener had
/// thrown; a sample's Dev tools use it to make a listener fail on purpose.
/// </summary>
public interface IOutboxDeliveryFilter
{
    /// <summary>Called before the listener; throw to fail this attempt.</summary>
    Task BeforeDeliveryAsync(OutboxDeliveryContext delivery, CancellationToken cancellationToken = default);
}