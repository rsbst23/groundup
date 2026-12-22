namespace GroundUp.Events.Outbox;

/// <summary>Wakes the outbox worker when an event is stored in this process (GU-125), so it does not wait for the next poll.</summary>
public sealed class OutboxSignal
{
    private readonly SemaphoreSlim _signal = new(0, 1);

    /// <summary>Wakes the worker (once, however many times it is called before the worker wakes).</summary>
    public void Notify()
    {
        try
        {
            _signal.Release();
        }
        catch (SemaphoreFullException)
        {
            // Already signalled
        }
    }

    /// <summary>Waits for <see cref="Notify"/> or <paramref name="timeout"/>; true when woken.</summary>
    public Task<bool> WaitAsync(TimeSpan timeout, CancellationToken cancellationToken) => _signal.WaitAsync(timeout, cancellationToken);
}