namespace GroundUp.Observability;

/// <summary>What an application tells <see cref="ObservabilityServiceCollectionExtensions.AddGroundUpObservability"/> (GU-123).</summary>
public sealed class GroundUpObservabilityOptions
{
    /// <summary>The configuration key of the OTLP endpoint (the OpenTelemetry standard); unset, nothing is exported.</summary>
    public const string OtlpEndpointKey = "OTEL_EXPORTER_OTLP_ENDPOINT";

    /// <summary>The configuration key of the JSON log file's path (relative to the content root); unset, no file.</summary>
    public const string LogFileKey = "GroundUp:Observability:LogFile";

    /// <summary>The service's name in logs and traces; the application's name when left out.</summary>
    public string? ServiceName { get; set; }

    /// <summary>More activity sources to trace, by name: the application's own.</summary>
    public IList<string> Sources { get; } = new List<string>();
}
