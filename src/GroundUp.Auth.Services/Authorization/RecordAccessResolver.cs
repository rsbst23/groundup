using GroundUp.Auth.Core.Dtos;
using GroundUp.Auth.Data.Abstractions;
using GroundUp.Auth.Services.Configuration;
using GroundUp.Core.Abstractions;
using GroundUp.Core.Scopes;
using GroundUp.Core.Security;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace GroundUp.Auth.Services.Authorization;

/// <summary>
/// The auth module's <see cref="IRecordAccessResolver"/> (GU-40, D12). Per scope: the feature permission as
/// <see cref="IPermissionService"/> decides it, and the pair keys of the roles the person holds there (from its
/// cached grants). For the permission: the policies owned along each scope's chain that allow or deny it, cached
/// per scope and key and dropped when a chain scope's version moves (a policy edit bumps its owner's), so an edit
/// counts on the next request without any recompute. Answers are kept for the rest of the request (scoped).
/// <para>No bypass (D9): a built-in Admin and a System Admin hold the feature, but their pair keys are only those
/// of their real roles. Fails closed: a scope whose chain or policies cannot be read gets nothing.</para>
/// </summary>
public sealed class RecordAccessResolver : IRecordAccessResolver
{
    private readonly ICurrentUser _currentUser;
    private readonly IRecordAccessScope _accessScope;
    private readonly IPermissionService _permissions;
    private readonly IPolicyRepository _policies;
    private readonly IScopeChainService _chains;
    private readonly IMemoryCache _cache;
    private readonly PermissionCacheVersions _versions;
    private readonly AuthOptions _options;
    private readonly ILogger<RecordAccessResolver> _logger;
    private readonly Dictionary<(Guid User, string Key, ScopeRef Scope), ScopeAccess> _scopeAnswers = [];
    private readonly Dictionary<(string Key, ScopeRef Scope), PermissionPolicyIdsDto?> _policyAnswers = [];

    /// <summary>Initializes a new instance of the <see cref="RecordAccessResolver"/> class.</summary>
    public RecordAccessResolver(
        ICurrentUser currentUser,
        IRecordAccessScope accessScope,
        IPermissionService permissions,
        IPolicyRepository policies,
        IScopeChainService chains,
        IMemoryCache cache,
        PermissionCacheVersions versions,
        IOptions<AuthOptions> options,
        ILogger<RecordAccessResolver>? logger = null)
    {
        _currentUser = currentUser;
        _accessScope = accessScope;
        _permissions = permissions;
        _policies = policies;
        _chains = chains;
        _cache = cache;
        _versions = versions;
        _options = options.Value;
        _logger = logger ?? NullLogger<RecordAccessResolver>.Instance;
    }

    /// <inheritdoc />
    public async Task<RecordAccess> ResolveAsync(
        string permissionKey,
        IReadOnlyCollection<ScopeRef> scopes,
        Guid? userId = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(permissionKey);
        ArgumentNullException.ThrowIfNull(scopes);
        var user = userId ?? _accessScope.Current?.UserId ?? _currentUser.UserId;
        if (user == Guid.Empty)
        {
            return RecordAccess.None(scopes);
        }

        var answers = new List<ScopeAccess>();
        var allowing = new HashSet<Guid>();
        var denying = new HashSet<Guid>();
        foreach (var scope in scopes.Distinct())
        {
            var policies = await PoliciesAsync(permissionKey, scope, cancellationToken);
            if (policies is null)
            {
                // Without the Denies nothing may be shown: fail closed
                answers.Add(ScopeAccess.Failed(scope));
                continue;
            }

            answers.Add(await ScopeAnswerAsync(user, permissionKey, scope, cancellationToken));
            allowing.UnionWith(policies.Allowing);
            denying.UnionWith(policies.Denying);
        }

        return new RecordAccess(answers, allowing.ToList(), denying.ToList());
    }

    private async Task<ScopeAccess> ScopeAnswerAsync(Guid user, string permissionKey, ScopeRef scope, CancellationToken cancellationToken)
    {
        if (_scopeAnswers.TryGetValue((user, permissionKey, scope), out var known))
        {
            return known;
        }

        var featureHeld = await _permissions.HasPermissionAtScopeAsync(user, permissionKey, scope, cancellationToken);
        var roles = await _permissions.GetRoleIdsAtScopeAsync(user, scope, cancellationToken);
        var answer = new ScopeAccess(scope, featureHeld, roles.Select(r => AccessPairKey.Of(scope.ScopeId, r)).ToList());
        _scopeAnswers[(user, permissionKey, scope)] = answer;
        return answer;
    }

    /// <summary>The policies along the scope's chain that allow or deny the key; null when they cannot be read.</summary>
    private async Task<PermissionPolicyIdsDto?> PoliciesAsync(string permissionKey, ScopeRef scope, CancellationToken cancellationToken)
    {
        if (_policyAnswers.TryGetValue((permissionKey, scope), out var known))
        {
            return known;
        }

        var chain = await _chains.GetChainAsync(scope, cancellationToken);
        PermissionPolicyIdsDto? answer = null;
        if (chain is not null)
        {
            // Versions are read before the load: a change saved meanwhile leaves the stored entry stale (as PermissionService does)
            var versions = chain.Nodes.Select(n => _versions.Current(n.Scope.ScopeId)).ToList();
            var cacheKey = $"groundup:record-access:policies:{scope.ScopeId:N}:{permissionKey}";
            if (_cache.TryGetValue(cacheKey, out CachedPolicies? cached) && cached is not null && cached.Versions.SequenceEqual(versions))
            {
                answer = cached.Policies;
            }
            else
            {
                var read = await _policies.GetPolicyIdsForPermissionAsync(
                    permissionKey, chain.Nodes.Select(n => n.Scope.ScopeId).ToList(), cancellationToken);
                if (read is { Success: true, Data: not null })
                {
                    answer = read.Data;
                    _cache.Set(cacheKey, new CachedPolicies(versions, answer), TimeSpan.FromMinutes(_options.PermissionCacheTtlMinutes));
                }
                else
                {
                    _logger.LogWarning("Could not read the policies for {PermissionKey} at scope {ScopeId}: {Message}", permissionKey, scope.ScopeId, read?.Message);
                }
            }
        }

        _policyAnswers[(permissionKey, scope)] = answer;
        return answer;
    }

    private sealed record CachedPolicies(IReadOnlyList<long> Versions, PermissionPolicyIdsDto Policies);
}
