using System.Diagnostics;
using System.Security.Claims;
using GroundUp.Auth.Services.Configuration;
using GroundUp.Auth.Services.Identity;
using GroundUp.Auth.Services.Token;
using GroundUp.Core;
using GroundUp.Core.Diagnostics;
using GroundUp.Core.Scopes;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace GroundUp.Auth.Api.Middleware;

/// <summary>
/// The one place that turns a request into its current scope and tenant (GU-112 design §1). Without
/// an <c>X-GroundUp-Scope</c> header the token's defaults apply (<c>tid</c>, and <c>scp</c> through
/// <see cref="JwtCurrentScope"/>). With it, <see cref="IRequestScopeResolver"/> checks the scope for
/// the signed-in user, and the request runs in that scope and its organization: each browser tab can
/// work in its own scope. Replaces <c>JwtTenantResolutionMiddleware</c>.
/// <para>
/// Runs after authentication and the token refresh, before the host check and CSRF. The header is
/// ignored on <c>/auth/*</c> (except <c>GET /auth/me</c>) and <c>/setup/*</c>, so signing out,
/// refreshing and changing the token's default always work on the token itself.
/// </para>
/// </summary>
public sealed class RequestScopeResolutionMiddleware
{
    /// <summary>The header a request names its scope in: <c>{levelKey}:{scopeId}</c>.</summary>
    public const string HeaderName = "X-GroundUp-Scope";

    /// <summary>The resolve API's path (GU-117), which ignores the header.</summary>
    internal const string ResolvePath = "/api/scopes/resolve";

    private readonly RequestDelegate _next;
    private readonly ILogger<RequestScopeResolutionMiddleware> _logger;

    /// <summary>Initializes a new instance of <see cref="RequestScopeResolutionMiddleware"/>.</summary>
    public RequestScopeResolutionMiddleware(RequestDelegate next, ILogger<RequestScopeResolutionMiddleware> logger)
    {
        _next = next;
        _logger = logger;
    }

    /// <summary>Resolves the request's scope and tenant, or refuses the request.</summary>
    /// <param name="context">The current HTTP context.</param>
    public async Task InvokeAsync(HttpContext context)
    {
        var options = context.RequestServices.GetRequiredService<IOptions<AuthOptions>>().Value;
        var tenantContext = context.RequestServices.GetRequiredService<TenantContext>();
        var user = context.User;
        var signedIn = user.Identity?.IsAuthenticated == true;

        // The token's defaults
        var tokenTenant = signedIn && Guid.TryParse(user.FindFirst(options.TenantIdClaimType)?.Value, out var tid) ? tid : (Guid?)null;
        if (tokenTenant is { } defaultTenant)
        {
            tenantContext.TenantId = defaultTenant;
        }

        var userId = signedIn && Guid.TryParse(user.FindFirst(options.UserIdClaimType)?.Value ?? user.FindFirst("sub")?.Value, out var id) ? id : Guid.Empty;

        // The token's default scope, unless the request names one that is allowed
        var scopeKey = TokenScopeKey(user, tokenTenant);
        RequestScopeResult? refused = null;
        var header = context.Request.Headers[HeaderName].ToString();
        if (signedIn && !string.IsNullOrWhiteSpace(header) && AppliesTo(context.Request))
        {
            var token = new RequestTokenFacts(tokenTenant, ReadUnixTime(user, "iat") ?? DateTimeOffset.MinValue, ReadUnixTime(user, "auth_time"));
            var resolver = context.RequestServices.GetRequiredService<IRequestScopeResolver>();
            var result = await resolver.ResolveAsync(userId, header, token, context.RequestAborted);
            if (result.Allowed)
            {
                var requestScope = context.RequestServices.GetRequiredService<RequestScope>();
                ScopeClaim.TryParse(header.Trim(), out var levelKey, out _);
                requestScope.Set(result.Scope!.Value, levelKey, result.TenantId);
                tenantContext.TenantId = result.TenantId;
                scopeKey = header.Trim();
            }
            else
            {
                refused = result;
            }
        }

        // GU-123: who and where, on every log line and the span of the rest of the request (two tabs, two scopes)
        using var requestContext = BeginRequestContext(context, userId, tenantContext.TenantId, scopeKey);
        if (refused is not null)
        {
            _logger.LogInformation(
                "Request scope {Scope} refused for user {UserId}: {ErrorCode}", header.Trim(), userId, refused.ErrorCode);
            await WriteRefusalAsync(context, refused);
            return;
        }

        await _next(context);
    }

    /// <summary>
    /// Opens the request's log scope with the fields that are known (unknown ones are left out, not empty) and puts the
    /// same values on the request's span. Null when nothing is known (signed out).
    /// </summary>
    private IDisposable? BeginRequestContext(HttpContext context, Guid userId, Guid tenantId, string? scopeKey)
    {
        var fields = new Dictionary<string, object>();
        var span = Activity.Current;
        if (context.RequestServices.GetService<RequestLogContext>() is { } logContext)
        {
            logContext.UserId = userId == Guid.Empty ? null : userId;
            logContext.TenantId = tenantId == Guid.Empty ? null : tenantId;
            logContext.ScopeKey = string.IsNullOrWhiteSpace(scopeKey) ? null : scopeKey;
        }

        if (userId != Guid.Empty)
        {
            fields[GroundUpTelemetry.Properties.UserId] = userId;
            span?.SetTag(GroundUpTelemetry.Tags.UserId, userId.ToString());
        }

        if (tenantId != Guid.Empty)
        {
            fields[GroundUpTelemetry.Properties.TenantId] = tenantId;
            span?.SetTag(GroundUpTelemetry.Tags.TenantId, tenantId.ToString());
        }

        if (!string.IsNullOrWhiteSpace(scopeKey))
        {
            fields[GroundUpTelemetry.Properties.ScopeKey] = scopeKey;
            span?.SetTag(GroundUpTelemetry.Tags.ScopeKey, scopeKey);
        }

        return fields.Count == 0 ? null : _logger.BeginScope(fields);
    }

    /// <summary>The token's default scope: its <c>scp</c> claim, else its organization, else none.</summary>
    private static string? TokenScopeKey(ClaimsPrincipal user, Guid? tokenTenant)
    {
        var claim = user.FindFirst(ScopeClaim.Type)?.Value;
        if (ScopeClaim.TryParse(claim, out var levelKey, out var scopeId))
        {
            return ScopeClaim.Format(levelKey, scopeId);
        }

        return tokenTenant is { } tenant ? ScopeClaim.Format(ScopeLevelKeys.Tenant, tenant) : null;
    }

    /// <summary>
    /// Every path but <c>/auth/*</c> (except <c>GET /auth/me</c>), <c>/setup/*</c> (design §1.4) and
    /// <c>/api/scopes/resolve</c>: resolving an address must not be checked against the scope the tab
    /// was in before (GU-117).
    /// </summary>
    internal static bool AppliesTo(HttpRequest request)
    {
        var path = request.Path;
        if (path.StartsWithSegments("/setup", StringComparison.OrdinalIgnoreCase)
            || path.Equals(ResolvePath, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (path.StartsWithSegments("/auth", StringComparison.OrdinalIgnoreCase))
        {
            return HttpMethods.IsGet(request.Method)
                && path.Equals("/auth/me", StringComparison.OrdinalIgnoreCase);
        }

        return true;
    }

    private static DateTimeOffset? ReadUnixTime(ClaimsPrincipal user, string claimType)
        => long.TryParse(user.FindFirst(claimType)?.Value, out var seconds) ? DateTimeOffset.FromUnixTimeSeconds(seconds) : null;

    private static async Task WriteRefusalAsync(HttpContext context, RequestScopeResult result)
    {
        context.Response.StatusCode = result.StatusCode;
        context.Response.ContentType = "application/json";
        await context.Response.WriteAsJsonAsync(new
        {
            success = false,
            message = result.Message,
            errorCode = result.ErrorCode,
            statusCode = result.StatusCode
        });
    }
}
