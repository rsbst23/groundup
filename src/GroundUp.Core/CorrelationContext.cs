using GroundUp.Core.Abstractions;

namespace GroundUp.Core;

/// <summary>
/// <see cref="ICorrelationContext"/> over an async-local value (GU-123): each request and each background run sees its
/// own correlation ID, and an awaited call keeps it. <see cref="Begin"/> sets it for a unit of work and puts the previous
/// value back when that ends, so nested and sequential units never leak into each other.
/// </summary>
public sealed class CorrelationContext : ICorrelationContext
{
    private static readonly AsyncLocal<string?> Current = new();

    /// <inheritdoc />
    public string? CorrelationId => Current.Value;

    /// <summary>
    /// Makes <paramref name="correlationId"/> the current correlation ID until the result is disposed; then the
    /// previous one (or none) is current again.
    /// </summary>
    /// <param name="correlationId">The ID, for example the request's <c>X-Correlation-Id</c> or a new GUID.</param>
    public static IDisposable Begin(string correlationId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(correlationId);
        var previous = Current.Value;
        Current.Value = correlationId;
        return new Restore(previous);
    }

    private sealed class Restore(string? previous) : IDisposable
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
