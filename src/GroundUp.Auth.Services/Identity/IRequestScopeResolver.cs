using GroundUp.Core.Scopes;

namespace GroundUp.Auth.Services.Identity;

/// <summary>
/// Checks the scope a request names (GU-112, <c>X-GroundUp-Scope: {levelKey}:{scopeId}</c>) for the
/// signed-in user: it exists, the user may enter it (the same rule as set-scope), and the token is
/// good for the scope's organization (not an enterprise organization signed in elsewhere, not
/// revoked there, within its maximum session length). Used by the scope resolution middleware only.
/// </summary>
public interface IRequestScopeResolver
{
    /// <summary>The checked scope and its organization, or why it is refused.</summary>
    /// <param name="userId">The token's user.</param>
    /// <param name="headerValue">The header's value.</param>
    /// <param name="token">What the token says about the session.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task<RequestScopeResult> ResolveAsync(
        Guid userId, string headerValue, RequestTokenFacts token, CancellationToken cancellationToken = default);
}

/// <summary>What the token says about the session, for the checks of another organization.</summary>
/// <param name="TenantId">The token's tenant (<c>tid</c>), or null for a tenantless token.</param>
/// <param name="IssuedAt">The token's issue time (<c>iat</c>).</param>
/// <param name="AuthTime">When the person signed in (<c>auth_time</c>), or null.</param>
public sealed record RequestTokenFacts(Guid? TenantId, DateTimeOffset IssuedAt, DateTimeOffset? AuthTime);

/// <summary>A resolved scope, or the refusal to send.</summary>
/// <param name="Scope">The scope, when allowed.</param>
/// <param name="TenantId">Its organization (<see cref="Guid.Empty"/> when none), when allowed.</param>
/// <param name="StatusCode">The refusal's status, when refused.</param>
/// <param name="ErrorCode">The refusal's code, when refused.</param>
/// <param name="Message">The refusal's message, when refused.</param>
public sealed record RequestScopeResult(
    ScopeRef? Scope, Guid TenantId, int StatusCode = 200, string? ErrorCode = null, string? Message = null)
{
    /// <summary>Whether the scope may be used.</summary>
    public bool Allowed => Scope is not null;

    /// <summary>An allowed scope.</summary>
    public static RequestScopeResult Ok(ScopeRef scope, Guid tenantId) => new(scope, tenantId);

    /// <summary>A refusal.</summary>
    public static RequestScopeResult Refused(int statusCode, string errorCode, string message)
        => new(null, Guid.Empty, statusCode, errorCode, message);
}
