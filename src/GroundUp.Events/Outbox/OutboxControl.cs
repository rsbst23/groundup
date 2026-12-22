namespace GroundUp.Events.Outbox;

/// <summary>The process's <see cref="IOutboxControl"/> (a singleton).</summary>
public sealed class OutboxControl : IOutboxControl
{
    private volatile bool _paused;

    /// <inheritdoc />
    public bool Paused
    {
        get => _paused;
        set => _paused = value;
    }
}