using GroundUp.Auth.Services.Token;
using GroundUp.Core.Abstractions;
using GroundUp.Core.Scopes;
using GroundUp.Services.Scopes;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace GroundUp.Auth.Services.Identity;

/// <summary>
/// The current scope of an HTTP request (GU-105, GU-112): the scope the request named in
/// <c>X-GroundUp-Scope</c> (<see cref="RequestScope"/>, checked by the resolution middleware), else
/// the token's <c>scp</c> claim when present, else the
/// <see cref="DefaultCurrentScope"/> rule (the current tenant, else System). A malformed claim or an
/// unknown level key is ignored and logged. Replaces the default with <c>AddGroundUpAuth</c>.
/// </summary>
public sealed class JwtCurrentScope : ICurrentScope
{
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IScopeLevelRegistry _levels;
    private readonly DefaultCurrentScope _fallback;
    private readonly ILogger<JwtCurrentScope> _logger;
    private readonly RequestScope? _requestScope;

    /// <summary>
    /// Initializes a new instance of the <see cref="JwtCurrentScope"/> class.
    /// </summary>
    /// <param name="httpContextAccessor">Provides the current request's principal.</param>
    /// <param name="tenantContext">The current tenant, for the fallback.</param>
    /// <param name="levels">The scope levels.</param>
    /// <param name="logger">Logs ignored claims.</param>
    public JwtCurrentScope(
        IHttpContextAccessor httpContextAccessor,
        ITenantContext tenantContext,
        IScopeLevelRegistry levels,
        ILogger<JwtCurrentScope> logger,
        RequestScope? requestScope = null)
    {
        _httpContextAccessor = httpContextAccessor;
        _requestScope = requestScope;
        _levels = levels;
        _fallback = new DefaultCurrentScope(tenantContext, levels);
        _logger = logger;
    }

    /// <inheritdoc />
    public async Task<ScopeRef?> GetAsync(CancellationToken cancellationToken = default)
    {
        // GU-112: the scope the request named, checked by the resolution middleware
        if (_requestScope?.Scope is { } named)
        {
            return named;
        }

        var user = _httpContextAccessor.HttpContext?.User;
        var value = user?.Identity?.IsAuthenticated == true ? user.FindFirst(ScopeClaim.Type)?.Value : null;
        if (value is null)
        {
            return await _fallback.GetAsync(cancellationToken);
        }

        if (!ScopeClaim.TryParse(value, out var levelKey, out var scopeId))
        {
            _logger.LogWarning("Ignoring a malformed {ClaimType} claim; using the tenant as the current scope", ScopeClaim.Type);
            return await _fallback.GetAsync(cancellationToken);
        }

        var level = await _levels.GetAsync(levelKey, cancellationToken);
        if (level is null)
        {
            _logger.LogWarning(
                "Ignoring the {ClaimType} claim for unknown level {LevelKey}; using the tenant as the current scope",
                ScopeClaim.Type, levelKey);
            return await _fallback.GetAsync(cancellationToken);
        }

        return new ScopeRef(level.Id, scopeId);
    }
}
