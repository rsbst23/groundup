using GroundUp.Core;
using GroundUp.Core.Abstractions;
using GroundUp.Core.Diagnostics;
using GroundUp.Observability;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OpenTelemetry.Trace;
using Serilog.Events;
using Serilog.Parsing;

namespace GroundUp.Tests.Unit.Observability;

/// <summary>
/// <c>GroundUp.Observability</c> (GU-123): no query string reaches a span, health checks are neither traced nor logged,
/// failures log as errors, Serilog's own lines get the correlation ID, and the setup registers what the framework reads.
/// </summary>
public sealed class ObservabilityTests
{
    [Theory]
    [InlineData("https://keycloak.example/admin/realms/r/users?email=ada%40example.com", "https://keycloak.example/admin/realms/r/users")]
    [InlineData("https://app.example/auth/callback?code=SECRET&state=x#top", "https://app.example/auth/callback")]
    [InlineData("https://app.example/api/projects", "https://app.example/api/projects")]
    public void WithoutQuery_KeepsThePathOnly(string address, string expected)
        => Assert.Equal(expected, TelemetryRules.WithoutQuery(new Uri(address)));

    [Fact]
    public void WithoutQuery_ARelativeAddress_KeepsThePathOnly()
        => Assert.Equal("/auth/callback", TelemetryRules.WithoutQuery(new Uri("/auth/callback?code=SECRET", UriKind.Relative)));

    [Theory]
    [InlineData("/health", true)]
    [InlineData("/HEALTH", true)]
    [InlineData("/health/live", true)]
    [InlineData("/ready", true)]
    [InlineData("/healthcare", false)]
    [InlineData("/api/health-plans", false)]
    public void IsHealthCheck_MatchesWholeSegments(string path, bool expected)
        => Assert.Equal(expected, TelemetryRules.IsHealthCheck(new PathString(path)));

    [Theory]
    [InlineData("/health", 200, false, LogEventLevel.Verbose)]
    [InlineData("/api/projects", 200, false, LogEventLevel.Information)]
    [InlineData("/api/projects", 404, false, LogEventLevel.Information)]
    [InlineData("/api/projects", 500, false, LogEventLevel.Error)]
    [InlineData("/api/projects", 200, true, LogEventLevel.Error)]
    public void RequestLevel_HealthChecksBelowEveryMinimum_FailuresAsErrors(string path, int status, bool threw, LogEventLevel expected)
    {
        var context = new DefaultHttpContext();
        context.Request.Path = path;
        context.Response.StatusCode = status;

        Assert.Equal(expected, TelemetryRules.RequestLevel(context, threw ? new InvalidOperationException() : null));
    }

    [Fact]
    public void CorrelationIdEnricher_AddsTheCurrentId_WhenTheLineHasNone_AndKeepsAnExistingOne()
    {
        var enricher = new CorrelationIdEnricher();
        var plain = Event();
        var tagged = Event();
        tagged.AddPropertyIfAbsent(new LogEventProperty("CorrelationId", new ScalarValue("from-the-scope")));

        using (CorrelationContext.Begin("current"))
        {
            enricher.Enrich(plain, new PropertyFactory());
            enricher.Enrich(tagged, new PropertyFactory());
        }

        var outside = Event();
        enricher.Enrich(outside, new PropertyFactory());

        Assert.Equal("\"current\"", plain.Properties["CorrelationId"].ToString());
        Assert.Equal("\"from-the-scope\"", tagged.Properties["CorrelationId"].ToString());
        Assert.False(outside.Properties.ContainsKey("CorrelationId"));
    }

    [Fact]
    public async Task AddGroundUpObservability_LogsThroughSerilog_AndRegistersWhatTheFrameworkReads()
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Production", ApplicationName = "Telemetry.Tests" });
        builder.AddGroundUpObservability(o => o.Sources.Add("Telemetry.Tests.Own"));
        await using var app = builder.Build();

        Assert.Contains("Serilog", app.Services.GetRequiredService<ILoggerFactory>().GetType().FullName);
        // The request logging writes through the host's own logger, never the process-wide one
        Assert.NotNull(app.Services.GetService<Serilog.ILogger>());
        Assert.NotSame(Serilog.Log.Logger, app.Services.GetService<Serilog.ILogger>());
        Assert.IsType<CorrelationContext>(app.Services.GetRequiredService<ICorrelationContext>());
        using var scope = app.Services.CreateScope();
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<RequestLogContext>());
        Assert.NotNull(app.Services.GetService<TracerProvider>());
    }

    private static LogEvent Event()
        => new(DateTimeOffset.UtcNow, LogEventLevel.Information, null, new MessageTemplateParser().Parse("Hello"), []);

    private sealed class PropertyFactory : Serilog.Core.ILogEventPropertyFactory
    {
        public LogEventProperty CreateProperty(string name, object? value, bool destructureObjects = false)
            => new(name, new ScalarValue(value));
    }
}
