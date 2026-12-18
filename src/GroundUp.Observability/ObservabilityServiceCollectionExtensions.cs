using GroundUp.Core;
using GroundUp.Core.Abstractions;
using GroundUp.Core.Diagnostics;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using Serilog;
using Serilog.Events;
using Serilog.Formatting.Compact;
using Serilog.Sinks.OpenTelemetry;

namespace GroundUp.Observability;

/// <summary>
/// GroundUp's logging and telemetry (GU-123), optional: Serilog as the provider under <c>ILogger&lt;T&gt;</c>, one log
/// line per request, OpenTelemetry traces and metrics, and OTLP export when an endpoint is configured. GroundUp's other
/// packages add their context through log scopes and span tags, so an application with its own setup gets it too.
/// Replacing Serilog is a change here only.
/// </summary>
public static class ObservabilityServiceCollectionExtensions
{
    private const string DevelopmentTemplate = "[{Timestamp:HH:mm:ss} {Level:u3}] {CorrelationId} {Message:lj}{NewLine}{Exception}";

    /// <summary>
    /// Sets up Serilog and OpenTelemetry. Defaults (Information; Microsoft, EF Core and HttpClient at Warning; the host's
    /// lifetime lines at Information) are overridden by the <c>Serilog</c> configuration section, and an
    /// <c>ILogEventSink</c> registered in services is written to as well. Console output is readable in Development and
    /// compact JSON elsewhere; <see cref="GroundUpObservabilityOptions.LogFileKey"/> adds a JSON file;
    /// <see cref="GroundUpObservabilityOptions.OtlpEndpointKey"/> exports logs, traces and metrics.
    /// </summary>
    /// <param name="builder">The application builder.</param>
    /// <param name="configure">The service name and the application's own activity sources.</param>
    public static WebApplicationBuilder AddGroundUpObservability(this WebApplicationBuilder builder, Action<GroundUpObservabilityOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(builder);
        var options = new GroundUpObservabilityOptions();
        configure?.Invoke(options);
        var serviceName = options.ServiceName ?? builder.Environment.ApplicationName;
        var configuration = builder.Configuration;
        var otlpEndpoint = configuration[GroundUpObservabilityOptions.OtlpEndpointKey];
        var export = !string.IsNullOrWhiteSpace(otlpEndpoint);
        var logFile = configuration[GroundUpObservabilityOptions.LogFileKey];
        var development = builder.Environment.IsDevelopment();
        var contentRoot = builder.Environment.ContentRootPath;

        builder.Services.TryAddSingleton<ICorrelationContext, CorrelationContext>();
        builder.Services.TryAddScoped<RequestLogContext>();

        builder.Services.AddSerilog((services, logger) =>
        {
            logger
                .MinimumLevel.Information()
                .MinimumLevel.Override("Microsoft", LogEventLevel.Warning)
                .MinimumLevel.Override("Microsoft.Hosting.Lifetime", LogEventLevel.Information)
                .MinimumLevel.Override("Microsoft.EntityFrameworkCore", LogEventLevel.Warning)
                .MinimumLevel.Override("System.Net.Http", LogEventLevel.Warning)
                .ReadFrom.Configuration(configuration)
                .ReadFrom.Services(services)
                .Enrich.FromLogContext()
                .Enrich.With(new CorrelationIdEnricher())
                .Enrich.WithProperty("Service", serviceName);

            if (development)
                logger.WriteTo.Console(outputTemplate: DevelopmentTemplate);
            else
                logger.WriteTo.Console(new RenderedCompactJsonFormatter());

            if (!string.IsNullOrWhiteSpace(logFile))
            {
                logger.WriteTo.File(
                    new RenderedCompactJsonFormatter(),
                    Path.GetFullPath(Path.Combine(contentRoot, logFile)),
                    rollingInterval: RollingInterval.Day,
                    retainedFileCountLimit: 3,
                    shared: true);
            }

            if (export)
            {
                logger.WriteTo.OpenTelemetry(sink =>
                {
                    sink.Endpoint = otlpEndpoint!;
                    sink.Protocol = OtlpProtocol.Grpc;
                    sink.ResourceAttributes = new Dictionary<string, object> { ["service.name"] = serviceName };
                });
            }
        }, preserveStaticLogger: true);
        // Each host keeps its own logger: the process-wide Log.Logger is left alone, so two hosts in one process (tests)
        // never write through each other's

        builder.Services.AddOpenTelemetry()
            .ConfigureResource(resource => resource.AddService(serviceName))
            .WithTracing(tracing =>
            {
                tracing
                    .AddAspNetCoreInstrumentation(aspNet =>
                    {
                        aspNet.Filter = context => !TelemetryRules.IsHealthCheck(context.Request.Path);
                        // D6: the path and route only; the query carries codes and emails
                        aspNet.EnrichWithHttpRequest = (activity, _) => activity.SetTag("url.query", null);
                    })
                    .AddHttpClientInstrumentation(http =>
                    {
                        http.EnrichWithHttpRequestMessage = (activity, request) =>
                        {
                            if (request.RequestUri is { } uri)
                                activity.SetTag("url.full", TelemetryRules.WithoutQuery(uri));
                        };
                    })
                    .AddSource("Npgsql", GroundUpTelemetry.EventsSourceName, GroundUpTelemetry.BackgroundSourceName);
                foreach (var source in options.Sources)
                    tracing.AddSource(source);
                if (export)
                    tracing.AddOtlpExporter();
            })
            .WithMetrics(metrics =>
            {
                metrics.AddAspNetCoreInstrumentation().AddHttpClientInstrumentation().AddRuntimeInstrumentation();
                if (export)
                    metrics.AddOtlpExporter();
            });

        return builder;
    }

    /// <summary>
    /// One log line per request: <c>HTTP GET /api/projects responded 200 in 12 ms</c>, with the path only (never the query),
    /// the correlation ID and, when the auth module ran, the user, tenant and scope. Health checks are not logged. Call it
    /// after <c>UseGroundUpMiddleware</c> (so the correlation ID is known) and before <c>UseGroundUpAuth</c> (so requests the
    /// auth module refuses are logged too).
    /// </summary>
    public static IApplicationBuilder UseGroundUpRequestLogging(this IApplicationBuilder app)
        => app.UseSerilogRequestLogging(logging =>
        {
            // The host's logger, not the process-wide Log.Logger (see AddGroundUpObservability)
            logging.Logger = app.ApplicationServices.GetService<Serilog.ILogger>();
            logging.MessageTemplate = "HTTP {RequestMethod:l} {RequestPath:l} responded {StatusCode} in {Elapsed:0} ms";
            logging.GetLevel = (context, _, exception) => TelemetryRules.RequestLevel(context, exception);
            logging.EnrichDiagnosticContext = (diagnostics, context) =>
            {
                if (context.RequestServices.GetService<RequestLogContext>() is not { } request)
                    return;
                if (request.UserId is { } userId)
                    diagnostics.Set(GroundUpTelemetry.Properties.UserId, userId);
                if (request.TenantId is { } tenantId)
                    diagnostics.Set(GroundUpTelemetry.Properties.TenantId, tenantId);
                if (request.ScopeKey is { } scopeKey)
                    diagnostics.Set(GroundUpTelemetry.Properties.ScopeKey, scopeKey);
            };
        });
}
