using System.Diagnostics;
using Microsoft.Extensions.Logging;

namespace GroundUp.Core.Diagnostics;

/// <summary>
/// One unit of background work (GU-123): a cleanup sweep, the seeding, the startup migration. Each run has a correlation
/// ID of its own, a span from <see cref="GroundUpTelemetry.Background"/> named after the work, and a log scope with both,
/// so its log lines can be found and told apart from every request's. Dispose it when the work ends.
/// </summary>
/// <example>
/// <code>
/// using var run = BackgroundRun.Start(_logger, "AuthFlowState sweep");
/// try { await SweepAsync(ct); }
/// catch (Exception ex) { run.Fail(ex); _logger.LogError(ex, "The sweep failed"); }
/// </code>
/// </example>
public sealed class BackgroundRun : IDisposable
{
    private readonly IDisposable _correlation;
    private readonly Activity? _activity;
    private readonly IDisposable? _scope;
    private bool _disposed;

    private BackgroundRun(IDisposable correlation, Activity? activity, IDisposable? scope, string correlationId)
    {
        _correlation = correlation;
        _activity = activity;
        _scope = scope;
        CorrelationId = correlationId;
    }

    /// <summary>The run's correlation ID.</summary>
    public string CorrelationId { get; }

    /// <summary>Starts a run named <paramref name="name"/>, logging through <paramref name="logger"/>.</summary>
    /// <param name="logger">The logger whose scope carries the run's context (scopes reach every logger of the provider).</param>
    /// <param name="name">What the run does, as the span's name ("AuthFlowState sweep").</param>
    public static BackgroundRun Start(ILogger logger, string name)
    {
        ArgumentNullException.ThrowIfNull(logger);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        var correlationId = Guid.NewGuid().ToString();
        var correlation = CorrelationContext.Begin(correlationId);
        var activity = GroundUpTelemetry.Background.StartActivity(name, ActivityKind.Internal);
        activity?.SetTag(GroundUpTelemetry.Tags.CorrelationId, correlationId);
        var scope = logger.BeginScope(new Dictionary<string, object>
        {
            [GroundUpTelemetry.Properties.CorrelationId] = correlationId,
            [GroundUpTelemetry.Properties.BackgroundRun] = name,
        });
        return new BackgroundRun(correlation, activity, scope, correlationId);
    }

    /// <summary>Marks the run's span as failed with the exception's type (the caller logs the exception).</summary>
    public void Fail(Exception exception)
    {
        ArgumentNullException.ThrowIfNull(exception);
        _activity?.SetStatus(ActivityStatusCode.Error, exception.Message);
        _activity?.SetTag(GroundUpTelemetry.Tags.ErrorType, exception.GetType().FullName);
    }

    /// <summary>Ends the run: the log scope, the span, then the correlation ID (the previous one is current again).</summary>
    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        _scope?.Dispose();
        _activity?.Dispose();
        _correlation.Dispose();
    }
}
