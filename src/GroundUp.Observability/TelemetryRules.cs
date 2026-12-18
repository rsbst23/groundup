using Microsoft.AspNetCore.Http;
using Serilog.Events;

namespace GroundUp.Observability;

/// <summary>The small decisions of the setup, kept apart so they can be tested (GU-123).</summary>
internal static class TelemetryRules
{
    private static readonly string[] HealthPaths = ["/health", "/ready", "/alive"];

    /// <summary>An address without its query string or fragment, for spans: queries carry codes and emails (D6).</summary>
    public static string WithoutQuery(Uri uri)
        => uri.IsAbsoluteUri ? uri.GetLeftPart(UriPartial.Path) : uri.OriginalString.Split('?', '#')[0];

    /// <summary>Whether the path is a health check, which is neither traced nor logged.</summary>
    public static bool IsHealthCheck(PathString path)
        => HealthPaths.Any(health => path.StartsWithSegments(health, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// The level of a request's one log line: health checks below every minimum (not written), failures (an exception, or a
    /// 5xx) as errors, the rest as information.
    /// </summary>
    public static LogEventLevel RequestLevel(HttpContext context, Exception? exception)
    {
        if (IsHealthCheck(context.Request.Path))
            return LogEventLevel.Verbose;
        return exception is not null || context.Response.StatusCode >= StatusCodes.Status500InternalServerError
            ? LogEventLevel.Error
            : LogEventLevel.Information;
    }
}
