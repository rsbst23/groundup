using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;

namespace GroundUp.Tests.Common.Diagnostics;

/// <summary>One log line as a test sees it: its category, level, rendered message, and every scope value open when it was written.</summary>
/// <param name="Category">The logger's category.</param>
/// <param name="Level">The level.</param>
/// <param name="Message">The rendered message.</param>
/// <param name="Exception">The exception, if any.</param>
/// <param name="Properties">The template's values and the open scopes' values, innermost last.</param>
public sealed record CapturedLog(
    string Category,
    LogLevel Level,
    string Message,
    Exception? Exception,
    IReadOnlyDictionary<string, object?> Properties)
{
    /// <summary>A property's value as text, or null when the line does not have it.</summary>
    public string? this[string property] => Properties.TryGetValue(property, out var value) ? value?.ToString() : null;
}

/// <summary>
/// A logging provider that keeps every log line in memory with the scopes open around it (GU-123), for tests of what reaches
/// the logs. Provider-neutral: it reads scopes the way any scope-aware provider does. Register it in a test host
/// (<c>services.AddSingleton&lt;ILoggerProvider&gt;(provider)</c>) and look up lines by correlation ID, since test classes
/// share a host and run in parallel.
/// </summary>
public sealed class CapturingLoggerProvider : ILoggerProvider, ISupportExternalScope
{
    private readonly ConcurrentQueue<CapturedLog> _logs = new();
    private IExternalScopeProvider _scopes = new LoggerExternalScopeProvider();

    /// <summary>Every line so far, in order.</summary>
    public IReadOnlyList<CapturedLog> All => [.. _logs];

    /// <summary>The lines whose <c>CorrelationId</c> is <paramref name="correlationId"/>.</summary>
    public IReadOnlyList<CapturedLog> ForCorrelation(string correlationId)
        => _logs.Where(l => l["CorrelationId"] == correlationId).ToList();

    /// <inheritdoc />
    public ILogger CreateLogger(string categoryName) => new Logger(categoryName, this);

    /// <inheritdoc />
    public void SetScopeProvider(IExternalScopeProvider scopeProvider) => _scopes = scopeProvider;

    /// <inheritdoc />
    public void Dispose()
    {
    }

    private sealed class Logger(string category, CapturingLoggerProvider owner) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => owner._scopes.Push(state);

        public bool IsEnabled(LogLevel logLevel) => logLevel != LogLevel.None;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            var properties = new Dictionary<string, object?>();
            owner._scopes.ForEachScope((scope, props) => AddValues(scope, props), properties);
            AddValues(state, properties);
            owner._logs.Enqueue(new CapturedLog(category, logLevel, formatter(state, exception), exception, properties));
        }

        private static void AddValues(object? state, Dictionary<string, object?> properties)
        {
            if (state is IEnumerable<KeyValuePair<string, object?>> values)
            {
                foreach (var (key, value) in values)
                    properties[key] = value;
            }
            else if (state is IEnumerable<KeyValuePair<string, object>> plain)
            {
                foreach (var (key, value) in plain)
                    properties[key] = value;
            }
        }
    }
}
