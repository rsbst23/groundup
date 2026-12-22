namespace GroundUp.Events;

/// <summary>
/// The event being delivered (GU-39), over an async-local value: the outbox worker sets it around each delivery from
/// the stored event, and the buses around the listeners they run in a request. Read it through
/// <see cref="IEventDeliveryContext"/>.
/// </summary>
public static class EventDelivery
{
    private static readonly AsyncLocal<EventDeliveryInfo?> Value = new();

    /// <summary>The event being delivered, or null outside a delivery.</summary>
    public static EventDeliveryInfo? Current => Value.Value;

    /// <summary>Makes <paramref name="info"/> the event being delivered until the result is disposed.</summary>
    public static IDisposable Begin(EventDeliveryInfo info)
    {
        ArgumentNullException.ThrowIfNull(info);
        var previous = Value.Value;
        Value.Value = info;
        return new Restore(previous);
    }

    private sealed class Restore(EventDeliveryInfo? previous) : IDisposable
    {
        private bool _disposed;

        public void Dispose()
        {
            if (_disposed)
                return;
            _disposed = true;
            Value.Value = previous;
        }
    }
}