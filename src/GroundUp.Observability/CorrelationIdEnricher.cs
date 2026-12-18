using GroundUp.Core;
using GroundUp.Core.Diagnostics;
using Serilog.Core;
using Serilog.Events;

namespace GroundUp.Observability;

/// <summary>
/// Adds the current correlation ID to a log event that has none (GU-123): events Serilog writes itself, outside the
/// scopes GroundUp opens, such as the request line at the end of a request.
/// </summary>
internal sealed class CorrelationIdEnricher : ILogEventEnricher
{
    private readonly CorrelationContext _correlation = new();

    public void Enrich(LogEvent logEvent, ILogEventPropertyFactory propertyFactory)
    {
        if (logEvent.Properties.ContainsKey(GroundUpTelemetry.Properties.CorrelationId) || _correlation.CorrelationId is not { } id)
            return;
        logEvent.AddPropertyIfAbsent(propertyFactory.CreateProperty(GroundUpTelemetry.Properties.CorrelationId, id));
    }
}
