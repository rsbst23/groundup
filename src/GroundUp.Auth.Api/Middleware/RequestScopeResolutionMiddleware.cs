using System.Security.Claims;
using GroundUp.Auth.Services.Configuration;
using GroundUp.Auth.Services.Identity;
using GroundUp.Auth.Services.Token;
using GroundUp.Core;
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

        var header = context.Request.Headers[HeaderName].ToString();
        if (!signedIn || string.IsNullOrWhiteSpace(header) || !AppliesTo(context.Request))
        {
            await _next(context);
            return;
        }

        var userId = Guid.TryParse(user.FindFirst(options.UserIdClaimType)?.Value ?? user.FindFirst("sub")?.Value, out var id) ? id : Guid.Empty;
        var token = new RequestTokenFacts(tokenTenant, ReadUnixTime(user, "iat") ?? DateTimeOffset.MinValue, ReadUnixTime(user, "auth_time"));
        var resolver = context.RequestServices.GetRequiredService<IRequestScopeResolver>();
        var result = await resolver.ResolveAsync(userId, header, token, context.RequestAborted);
        if (!result.Allowed)
        {
            _logger.LogInformation(
                "Request scope {Scope} refused for user {UserId}: {ErrorCode}", header, userId, result.ErrorCode);
            await WriteRefusalAsync(context, result);
            return;
        }

        var requestScope = context.RequestServices.GetRequiredService<RequestScope>();
        ScopeClaim.TryParse(header.Trim(), out var levelKey, out _);
        requestScope.Set(result.Scope!.Value, levelKey, result.TenantId);
        tenantContext.TenantId = result.TenantId;

        using (_logger.BeginScope(new Dictionary<string, object> { ["ScopeKey"] = header.Trim(), ["TenantId"] = result.TenantId }))
        {
            await _next(context);
        }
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
