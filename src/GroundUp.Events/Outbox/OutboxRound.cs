namespace GroundUp.Events.Outbox;

/// <summary>What one round of the outbox worker did.</summary>
/// <param name="Delivered">Deliveries that succeeded.</param>
/// <param name="Retrying">Deliveries that failed and will be tried again.</param>
/// <param name="Failed">Deliveries that failed for good (the attempts used up, or an unknown event type or listener).</param>
/// <param name="Released">Deliveries put back unattempted because the app is stopping.</param>
public sealed record OutboxRound(int Delivered, int Retrying, int Failed, int Released)
{
    /// <summary>All the deliveries taken in the round.</summary>
    public int Taken => Delivered + Retrying + Failed + Released;
}