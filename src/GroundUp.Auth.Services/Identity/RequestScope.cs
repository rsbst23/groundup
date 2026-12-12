using GroundUp.Core.Scopes;

namespace GroundUp.Auth.Services.Identity;

/// <summary>
/// The scope this request runs in, when the request named one (GU-112, the <c>X-GroundUp-Scope</c>
/// header), as resolved and checked by the scope resolution middleware. Scoped: one per request.
/// <see cref="JwtCurrentScope"/> reads it before the token's <c>scp</c> default.
/// </summary>
public sealed class RequestScope
{
    /// <summary>The request's scope; null when the request named none (the token's defaults apply).</summary>
    public ScopeRef? Scope { get; private set; }

    /// <summary>The scope's level key, when the request named a scope.</summary>
    public string? LevelKey { get; private set; }

    /// <summary>The scope's organization; <see cref="Guid.Empty"/> for System and scopes outside any tenant.</summary>
    public Guid TenantId { get; private set; }

    /// <summary>Records the checked scope. Called once, by the resolution middleware.</summary>
    /// <param name="scope">The scope.</param>
    /// <param name="levelKey">Its level key.</param>
    /// <param name="tenantId">Its organization, or <see cref="Guid.Empty"/>.</param>
    public void Set(ScopeRef scope, string levelKey, Guid tenantId)
    {
        Scope = scope;
        LevelKey = levelKey;
        TenantId = tenantId;
    }
}
