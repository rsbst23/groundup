using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace GroundUp.Core.Security;

/// <summary>
/// <see cref="IRecordAccessScope"/> over an <see cref="AsyncLocal{T}"/>: a block applies to the code it runs and the
/// tasks that code awaits, and nested blocks restore the outer one when disposed. Register as a singleton.
/// </summary>
public sealed class RecordAccessScope : IRecordAccessScope
{
    private readonly AsyncLocal<RecordAccessOverride?> _current = new();
    private readonly ILogger<RecordAccessScope> _logger;

    /// <summary>Initializes a new instance of the <see cref="RecordAccessScope"/> class.</summary>
    /// <param name="logger">Logs each system access with its reason; optional.</param>
    public RecordAccessScope(ILogger<RecordAccessScope>? logger = null)
    {
        _logger = logger ?? NullLogger<RecordAccessScope>.Instance;
    }

    /// <inheritdoc />
    public RecordAccessOverride? Current => _current.Value;

    /// <inheritdoc />
    public IDisposable AsSystem(string reason)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        _logger.LogInformation("System access to secured records: {Reason}", reason);
        return Enter(RecordAccessOverride.System(reason));
    }

    /// <inheritdoc />
    public IDisposable AsUser(Guid userId)
    {
        if (userId == Guid.Empty)
        {
            throw new ArgumentException("A user is required.", nameof(userId));
        }

        return Enter(RecordAccessOverride.User(userId));
    }

    private Block Enter(RecordAccessOverride value)
    {
        var block = new Block(this, _current.Value);
        _current.Value = value;
        return block;
    }

    private sealed class Block(RecordAccessScope owner, RecordAccessOverride? previous) : IDisposable
    {
        private bool _disposed;

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            owner._current.Value = previous;
        }
    }
}
