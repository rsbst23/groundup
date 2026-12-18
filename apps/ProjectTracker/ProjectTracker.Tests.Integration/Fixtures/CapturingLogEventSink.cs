using System.Collections.Concurrent;
using Serilog.Core;
using Serilog.Events;

namespace ProjectTracker.Tests.Integration.Fixtures;

/// <summary>
/// Keeps every Serilog event the host writes (GU-123). The sample logs through Serilog (GroundUp.Observability), which
/// writes to the sinks registered in services, so this sees exactly what the console, the file and the dashboard get.
/// Test classes share the host: look events up by correlation ID.
/// </summary>
public sealed class CapturingLogEventSink : ILogEventSink
{
    private readonly ConcurrentQueue<LogEvent> _events = new();

    /// <summary>Every event so far.</summary>
    public IReadOnlyList<LogEvent> All => [.. _events];

    /// <summary>The events whose <c>CorrelationId</c> is <paramref name="correlationId"/>.</summary>
    public IReadOnlyList<LogEvent> ForCorrelation(string correlationId)
        => _events.Where(e => Text(e, "CorrelationId") == correlationId).ToList();

    /// <summary>A property's value as plain text, or null when the event does not have it.</summary>
    public static string? Text(LogEvent logEvent, string property)
        => logEvent.Properties.TryGetValue(property, out var value)
            ? value is ScalarValue scalar ? scalar.Value?.ToString() : value.ToString()
            : null;

    /// <summary>Everything an event would put in a log: its rendered message, its properties and its exception.</summary>
    public static string Everything(LogEvent logEvent)
        => string.Join(" | ",
            new[] { logEvent.RenderMessage(), logEvent.Exception?.ToString() ?? "" }
                .Concat(logEvent.Properties.Select(p => $"{p.Key}={p.Value}")));

    /// <inheritdoc />
    public void Emit(LogEvent logEvent) => _events.Enqueue(logEvent);
}
