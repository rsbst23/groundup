using Microsoft.AspNetCore.Http;

namespace GroundUp.Api.Middleware;

/// <summary>
/// Adds security headers to every response. Today that is <c>Referrer-Policy: same-origin</c>
/// (GU-112): page URLs carry the scope (<c>/s/{levelKey}:{scopeId}/...</c>), so they must not leak
/// to other sites through the <c>Referer</c> header.
/// </summary>
public sealed class SecurityHeadersMiddleware
{
    /// <summary>The referrer policy header name.</summary>
    public const string ReferrerPolicyHeader = "Referrer-Policy";

    /// <summary>The referrer policy value: the full URL to this origin, nothing to others.</summary>
    public const string ReferrerPolicyValue = "same-origin";

    private readonly RequestDelegate _next;

    /// <summary>
    /// Initializes a new instance of <see cref="SecurityHeadersMiddleware"/>.
    /// </summary>
    /// <param name="next">The next middleware in the pipeline.</param>
    public SecurityHeadersMiddleware(RequestDelegate next)
    {
        _next = next;
    }

    /// <summary>
    /// Sets the headers when the response starts, so they survive a handler that clears the
    /// response (for example the exception handler), and invokes the next middleware.
    /// </summary>
    /// <param name="context">The HTTP context.</param>
    public async Task InvokeAsync(HttpContext context)
    {
        context.Response.OnStarting(() =>
        {
            context.Response.Headers[ReferrerPolicyHeader] = ReferrerPolicyValue;
            return Task.CompletedTask;
        });

        await _next(context);
    }
}
