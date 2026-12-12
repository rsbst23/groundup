using GroundUp.Auth.Core;
using GroundUp.Auth.Core.Abstractions;
using GroundUp.Auth.Core.Enums;
using GroundUp.Auth.Data.Abstractions;
using GroundUp.Auth.Services.Session;
using GroundUp.Auth.Services.Token;
using GroundUp.Core;
using GroundUp.Core.Abstractions;
using GroundUp.Core.Scopes;
using Microsoft.Extensions.Caching.Memory;

namespace GroundUp.Auth.Services.Identity;

/// <summary>
/// Default <see cref="IRequestScopeResolver"/> (GU-112 design §1.2). The entry decision is cached for
/// two minutes under a key that carries the user's permission version and the versions of the scopes
/// on the chain, so any change to the user's access or to the roles and policies above the scope
/// makes the next request check again. Only allowed answers are cached.
/// </summary>
internal sealed class RequestScopeResolver : IRequestScopeResolver
{
    private static readonly TimeSpan EntryCacheDuration = TimeSpan.FromMinutes(2);
    private static readonly TimeSpan TenantCacheDuration = TimeSpan.FromMinutes(5);

    private readonly IScopeLevelRegistry _levels;
    private readonly IScopeChainService _chains;
    private readonly ScopeEntryRule _entryRule;
    private readonly ITenantRepository _tenants;
    private readonly ITokenRevocationStore _revocations;
    private readonly ISessionPolicyProvider _sessionPolicies;
    private readonly IMemoryCache _cache;
    private readonly PermissionCacheVersions? _versions;

    public RequestScopeResolver(
        IScopeLevelRegistry levels,
        IScopeChainService chains,
        IPermissionService permissions,
        IMembershipRepository memberships,
        ITenantRepository tenants,
        ITokenRevocationStore revocations,
        ISessionPolicyProvider sessionPolicies,
        IMemoryCache cache,
        PermissionCacheVersions? versions = null)
    {
        _levels = levels;
        _chains = chains;
        _entryRule = new ScopeEntryRule(permissions, memberships);
        _tenants = tenants;
        _revocations = revocations;
        _sessionPolicies = sessionPolicies;
        _cache = cache;
        _versions = versions;
    }

    /// <inheritdoc />
    public async Task<RequestScopeResult> ResolveAsync(
        Guid userId, string headerValue, RequestTokenFacts token, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(token);

        // 1. The header's shape
        if (!ScopeClaim.TryParse(headerValue?.Trim(), out var levelKey, out var scopeId))
        {
            return RequestScopeResult.Refused(400, AuthErrorCodes.InvalidScope, "The scope must be {levelKey}:{scopeId}.");
        }

        // 2. The scope and its chain; unknown and not allowed get the same answer
        var level = await _levels.GetAsync(levelKey, cancellationToken);
        var chain = level is null ? null : await _chains.GetChainAsync(new ScopeRef(level.Id, scopeId), cancellationToken);
        if (level is null || chain is null || userId == Guid.Empty)
        {
            return NotFound();
        }

        // 3. May the user enter it (the set-scope rule), cached
        if (!await CanEnterAsync(userId, chain, cancellationToken))
        {
            return NotFound();
        }

        // 4. The scope's organization; 5. the token must be good there too
        var organization = chain.OwningTenant?.Scope.ScopeId ?? Guid.Empty;
        if (organization != Guid.Empty && organization != token.TenantId)
        {
            var refusal = await CheckOtherOrganizationAsync(userId, organization, chain, token, cancellationToken);
            if (refusal is not null)
            {
                return refusal;
            }
        }

        return RequestScopeResult.Ok(chain.Scope.Scope, organization);
    }

    private async Task<bool> CanEnterAsync(Guid userId, ScopeChain chain, CancellationToken cancellationToken)
    {
        var key = EntryCacheKey(userId, chain);
        if (_cache.TryGetValue(key, out bool allowed) && allowed)
        {
            return true;
        }

        if (!await _entryRule.CanEnterAsync(userId, chain, cancellationToken))
        {
            return false;
        }

        _cache.Set(key, true, EntryCacheDuration);
        return true;
    }

    /// <summary>The entry cache key: the user, the scope, and every version that can change the answer.</summary>
    internal string EntryCacheKey(Guid userId, ScopeChain chain)
    {
        var userVersion = _versions?.CurrentUser(userId) ?? 0;
        var scopeVersions = string.Join('.', chain.Nodes.Select(n => _versions?.Current(n.Scope.ScopeId) ?? 0));
        var scope = chain.Scope.Scope;
        return $"scope-entry:{userId}:{scope.LevelId}:{scope.ScopeId}:u{userVersion}:s{scopeVersions}";
    }

    /// <summary>
    /// The token was issued for another organization (or none): enterprise sign-ins stay separate,
    /// and the organization's revocation cutoff and maximum session length apply (design §2).
    /// </summary>
    private async Task<RequestScopeResult?> CheckOtherOrganizationAsync(
        Guid userId, Guid organization, ScopeChain chain, RequestTokenFacts token, CancellationToken cancellationToken)
    {
        var tenantIds = chain.Nodes.Where(n => n.LevelKey == ScopeLevelKeys.Tenant).Select(n => n.Scope.ScopeId).ToList();
        if (token.TenantId is { } own && own != Guid.Empty)
        {
            tenantIds.Add(own);
        }

        var enterprise = await EnterpriseTenantsAsync(tenantIds, cancellationToken);
        if (enterprise.Overlaps(chain.Nodes.Select(n => n.Scope.ScopeId)))
        {
            return Reauth("This organization signs in through its own identity provider. Please sign in there.");
        }

        if (token.TenantId is { } tokenTenant && enterprise.Contains(tokenTenant))
        {
            return Reauth("An organization's own sign-in is good for that organization only. Please sign in again.");
        }

        if (await _revocations.IsRevokedAsync(userId, organization, token.IssuedAt, cancellationToken))
        {
            return RequestScopeResult.Refused(401, ErrorCodes.Unauthorized, "This session no longer has access to this organization.");
        }

        var policy = await _sessionPolicies.GetPolicyForTenantAsync(organization, cancellationToken);
        var signedInAt = token.AuthTime ?? token.IssuedAt;
        if (DateTimeOffset.UtcNow - signedInAt >= policy.AbsoluteLifetime)
        {
            return Reauth("Session has reached this organization's maximum lifetime. Please sign in again.");
        }

        return null;
    }

    /// <summary>Which of the tenants are enterprise organizations (their own realm), cached per tenant.</summary>
    private async Task<HashSet<Guid>> EnterpriseTenantsAsync(IReadOnlyCollection<Guid> tenantIds, CancellationToken cancellationToken)
    {
        var enterprise = new HashSet<Guid>();
        var unknown = new List<Guid>();
        foreach (var id in tenantIds.Distinct())
        {
            if (_cache.TryGetValue(TenantKindKey(id), out bool isEnterprise))
            {
                if (isEnterprise)
                {
                    enterprise.Add(id);
                }
            }
            else
            {
                unknown.Add(id);
            }
        }

        if (unknown.Count > 0)
        {
            var found = await _tenants.GetByIdsBypassFilterAsync(unknown, cancellationToken);
            foreach (var tenant in found.Data ?? [])
            {
                var isEnterprise = tenant.TenantType == TenantType.Enterprise || !string.IsNullOrEmpty(tenant.RealmName);
                _cache.Set(TenantKindKey(tenant.Id), isEnterprise, TenantCacheDuration);
                if (isEnterprise)
                {
                    enterprise.Add(tenant.Id);
                }
            }
        }

        return enterprise;
    }

    private static string TenantKindKey(Guid tenantId) => $"tenant-enterprise:{tenantId}";

    private static RequestScopeResult NotFound()
        => RequestScopeResult.Refused(404, AuthErrorCodes.ScopeNotFound, "Scope not found.");

    private static RequestScopeResult Reauth(string message)
        => RequestScopeResult.Refused(401, ErrorCodes.ReauthRequired, message);
}
