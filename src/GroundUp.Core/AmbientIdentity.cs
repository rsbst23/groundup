namespace GroundUp.Core;

/// <summary>
/// The user that background work acts for (GU-125), over an async-local value like <see cref="CorrelationContext"/>.
/// The outbox worker sets it to an event's user while a listener runs, so an <c>ICurrentUser</c> with no request to
/// read (for example the auth module's) answers with that user, and audit fields name them. <see cref="Begin"/> sets
/// it for a unit of work and puts the previous value back when that ends.
/// </summary>
public static class AmbientIdentity
{
    private static readonly AsyncLocal<Guid?> Current = new();

    /// <summary>The user of the background work in progress, or null outside one.</summary>
    public static Guid? UserId => Current.Value;

    /// <summary>
    /// Makes <paramref name="userId"/> the background user until the result is disposed; then the previous one (or
    /// none) is current again. A null or empty id means no user (an event published by the system).
    /// </summary>
    public static IDisposable Begin(Guid? userId)
    {
        var previous = Current.Value;
        Current.Value = userId is { } id && id != Guid.Empty ? id : null;
        return new Restore(previous);
    }

    private sealed class Restore(Guid? previous) : IDisposable
    {
        private bool _disposed;

        public void Dispose()
        {
            if (_disposed)
                return;
            _disposed = true;
            Current.Value = previous;
        }
    }
}
