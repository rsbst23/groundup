using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using FluentAssertions;
using GroundUp.Tests.Common.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ProjectTracker.Tests.Integration.Fixtures;
using Serilog.Events;

namespace ProjectTracker.Tests.Integration.Http;

/// <summary>
/// GU-123 in the sample, with GroundUp.Observability (Serilog and OpenTelemetry) as configured: one request line with its
/// context; the sign-in callback's code in no log line and no span (no emails is the framework's RequestContextTelemetryTests);
/// the database's spans under the request's; test hosts export nothing and write no log file.
/// </summary>
[Collection("Auth")]
public sealed class ObservabilityApiTests : OrganizationApiTestBase
{
    public ObservabilityApiTests(ProjectTrackerAuthFactory fixture) : base(fixture)
    {
    }

    private Task<HttpResponseMessage> SendAsync(HttpMethod method, string url, string? token, string correlationId, object? body = null)
    {
        var request = new HttpRequestMessage(method, url);
        if (token is not null)
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        request.Headers.Add("X-Correlation-Id", correlationId);
        if (body is not null)
            request.Content = JsonContent.Create(body);
        return Client.SendAsync(request);
    }

    /// <summary>Waits briefly for what is written as a request ends (its line, its span), checking every 50 ms.</summary>
    private static async Task<T> EventuallyAsync<T>(Func<T> read, Func<T, bool> done)
    {
        var value = read();
        for (var attempt = 0; attempt < 100 && !done(value); attempt++)
        {
            await Task.Delay(50);
            value = read();
        }

        return value;
    }

    private static string Text(LogEvent logEvent, string property) => CapturingLogEventSink.Text(logEvent, property) ?? "";

    [Fact]
    public async Task ARequest_WritesOneRequestLine_WithItsPathStatusAndContext()
    {
        var org = await SeedOrganizationAsync();
        var correlationId = $"line-{Guid.NewGuid():N}";

        (await SendAsync(HttpMethod.Get, "/api/projects?pageSize=5", org.AdminToken, correlationId)).StatusCode.Should().Be(HttpStatusCode.OK);

        var lines = await EventuallyAsync(
            () => Fixture.LogEvents.ForCorrelation(correlationId).Where(e => e.MessageTemplate.Text.StartsWith("HTTP ")).ToList(),
            found => found.Count > 0);
        var line = lines.Should().ContainSingle().Subject;
        line.Level.Should().Be(LogEventLevel.Information);
        Text(line, "RequestPath").Should().Be("/api/projects", "the query string is left out");
        Text(line, "StatusCode").Should().Be("200");
        Text(line, "UserId").Should().Be(org.AdminId.ToString());
        Text(line, "TenantId").Should().Be(org.TenantId.ToString());
        Text(line, "ScopeKey").Should().Be($"tenant:{org.TenantId}");
    }

    [Fact]
    public async Task TheSignInCallbacksCode_IsInNoLogLineAndNoSpan()
    {
        using var spans = new ActivityCapture("Microsoft.AspNetCore", "System.Net.Http", "Npgsql");
        var code = $"SECRET-CODE-{Guid.NewGuid():N}";
        var correlationId = $"callback-{Guid.NewGuid():N}";

        await SendAsync(HttpMethod.Get, $"/auth/callback?code={code}&state=not-a-state", token: null, correlationId);

        var trace = await EventuallyAsync(() => spans.ForCorrelation(correlationId), found => found.Count > 0);
        trace.Should().NotBeEmpty("the request's span is recorded");
        foreach (var span in trace)
        {
            span.DisplayName.Should().NotContain(code);
            span.TagObjects.Select(t => t.Value?.ToString() ?? "").Should().NotContain(value => value.Contains(code), $"span {span.DisplayName}");
        }

        Fixture.LogEvents.All.Select(CapturingLogEventSink.Everything).Should().NotContain(text => text.Contains(code));
    }

    [Fact]
    public async Task ARequest_HasTheDatabasesSpansUnderIt()
    {
        using var spans = new ActivityCapture("Microsoft.AspNetCore", "Npgsql");
        var org = await SeedOrganizationAsync();
        var correlationId = $"database-{Guid.NewGuid():N}";

        await SendAsync(HttpMethod.Get, "/api/projects", org.AdminToken, correlationId);

        var trace = await EventuallyAsync(() => spans.ForCorrelation(correlationId), found => found.Any(s => s.Source.Name == "Npgsql"));
        var request = trace.Should().ContainSingle(s => s.Source.Name == "Microsoft.AspNetCore").Subject;
        trace.Where(s => s.Source.Name == "Npgsql").Should().NotBeEmpty().And.OnlyContain(s => s.TraceId == request.TraceId);
    }

    [Fact]
    public void TheTestHost_ExportsNothing_AndWritesNoLogFile()
    {
        var configuration = Fixture.Services.GetRequiredService<IConfiguration>();

        configuration["OTEL_EXPORTER_OTLP_ENDPOINT"].Should().BeNullOrEmpty();
        configuration["GroundUp:Observability:LogFile"].Should().BeNullOrEmpty();
    }
}
