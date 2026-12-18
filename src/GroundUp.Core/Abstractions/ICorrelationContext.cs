namespace GroundUp.Core.Abstractions;

/// <summary>
/// The correlation ID of the current unit of work (GU-123): in a request, the ID the correlation middleware chose
/// (the valid incoming <c>X-Correlation-Id</c>, else a new one), which the response header and error bodies carry;
/// in a background run, the run's own. Every log line and span of that unit of work carries it. Any layer can read it,
/// with or without ASP.NET Core.
/// </summary>
public interface ICorrelationContext
{
    /// <summary>The current correlation ID; null outside a request or a background run.</summary>
    string? CorrelationId { get; }
}
