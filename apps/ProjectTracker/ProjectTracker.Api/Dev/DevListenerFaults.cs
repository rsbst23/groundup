using GroundUp.Events.Outbox;

namespace ProjectTracker.Api.Dev;

/// <summary>
/// Development only (GU-125): makes an outbox listener fail its next few deliveries on purpose, for the demo of retries.
/// A singleton; the Dev tools set it through <c>/api/dev/events/faults</c>.
/// </summary>
public sealed class DevListenerFaults : IOutboxDeliveryFilter
{
    /// <summary>The message of a failure made on purpose.</summary>
    public const string Message = "Failed on purpose (Dev tools)";

    /// <summary>The most failures one request can ask for.</summary>
    public const int MaxCount = 10;

    private readonly object _gate = new();
    private readonly Dictionary<string, int> _remaining = new(StringComparer.Ordinal);

    /// <summary>The next <paramref name="count"/> deliveries to <paramref name="listener"/> fail (0 clears it).</summary>
    public void Set(string listener, int count)
    {
        lock (_gate)
        {
            if (count <= 0)
                _remaining.Remove(listener);
            else
                _remaining[listener] = Math.Min(count, MaxCount);
        }
    }

    /// <summary>How many failures are left for <paramref name="listener"/>.</summary>
    public int RemainingFor(string listener)
    {
        lock (_gate)
            return _remaining.TryGetValue(listener, out var left) ? left : 0;
    }

    /// <summary>Clears every planned failure.</summary>
    public void Clear()
    {
        lock (_gate)
            _remaining.Clear();
    }

    /// <inheritdoc />
    public Task BeforeDeliveryAsync(OutboxDeliveryContext delivery, CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            if (!_remaining.TryGetValue(delivery.Listener, out var left))
                return Task.CompletedTask;
            if (left <= 1)
                _remaining.Remove(delivery.Listener);
            else
                _remaining[delivery.Listener] = left - 1;
        }
        throw new InvalidOperationException(Message);
    }
}