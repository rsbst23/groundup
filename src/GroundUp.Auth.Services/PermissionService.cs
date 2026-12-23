using GroundUp.Auth.Core.Dtos;
using GroundUp.Auth.Core.Enums;
using GroundUp.Auth.Data.Abstractions;
using GroundUp.Auth.Services.Configuration;
using GroundUp.Core.Abstractions;
using GroundUp.Core.Dtos.Scopes;
using GroundUp.Core.Results;
using GroundUp.Core.Scopes;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace GroundUp.Auth.Services;

/// <summary>
/// Resolves a user's effective permissions at a scope and caches them (GU-96, GU-103, GU-105).
/// <para>
/// A check at scope S (design §5.2):
/// <list type="number">
///   <item>An empty user, or a scope with no chain, holds nothing.</item>
///   <item>A System Admin holds everything (D18), checked before the cache.</item>
///   <item>Otherwise the grants at S's counted scopes (<see cref="CountedScopes"/>) are read in one
///   query, evaluated by <see cref="PermissionEvaluator"/> and cached.</item>
/// </list>
/// </para>
/// <para>
/// Cached per user and scope, versioned by user and by every scope of the full chain
/// (<see cref="PermissionCacheVersions"/>), with the configured TTL. Chains come from
/// <see cref="IScopeChainService"/>, which caches them. The cache is per process.
/// </para>
/// </summary>
public sealed class PermissionService : IPermissionService
{
    private readonly IUserRoleRepository _userRoleRepository;
    private readonly IScopeChainService _chains;
    private readonly IScopeLevelRegistry _levels;
    private readonly ICurrentScope _currentScope;
    private readonly IMemoryCache _cache;
    private readonly AuthOptions _options;
    private readonly PermissionCacheVersions _versions;
    private readonly ILogger<PermissionService> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="PermissionService"/> class.
    /// </summary>
    /// <param name="userRoleRepository">Repository for user-role assignments and grants.</param>
    /// <param name="chains">Walks a scope up to System.</param>
    /// <param name="levels">The registered levels (for their inherit flags).</param>
    /// <param name="currentScope">The current request's scope.</param>
    /// <param name="cache">In-memory cache for resolved permissions.</param>
    /// <param name="options">Auth configuration options.</param>
    /// <param name="versions">
    /// The per-scope and per-user cache versions (a singleton registered by <c>AddGroundUpAuth</c>).
    /// When not given, a private instance is used, so nothing ever makes cached entries stale before the TTL.
    /// </param>
    /// <param name="logger">Logger; optional.</param>
    public PermissionService(
        IUserRoleRepository userRoleRepository,
        IScopeChainService chains,
        IScopeLevelRegistry levels,
        ICurrentScope currentScope,
        IMemoryCache cache,
        IOptions<AuthOptions> options,
        PermissionCacheVersions? versions = null,
        ILogger<PermissionService>? logger = null)
    {
        _userRoleRepository = userRoleRepository;
        _chains = chains;
        _levels = levels;
        _currentScope = currentScope;
        _cache = cache;
        _options = options.Value;
        _versions = versions ?? new PermissionCacheVersions();
        _logger = logger ?? NullLogger<PermissionService>.Instance;
    }

    /// <inheritdoc />
    public async Task<bool> HasPermissionAsync(Guid userId, string permissionKey, CancellationToken cancellationToken = default)
    {
        var scope = await _currentScope.GetAsync(cancellationToken);
        return scope is { } current && await HasPermissionAtScopeAsync(userId, permissionKey, current, cancellationToken);
    }

    /// <inheritdoc />
    public async Task<bool> HasAnyPermissionAsync(Guid userId, IEnumerable<string> permissionKeys, CancellationToken cancellationToken = default)
    {
        if (await IsSystemAdminAsync(userId, cancellationToken))
        {
            return true;
        }

        var permissions = await GetAtCurrentScopeAsync(userId, cancellationToken);
        return permissionKeys.Any(permissions.Holds);
    }

    /// <inheritdoc />
    public async Task<HashSet<string>> GetUserPermissionsAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var permissions = await GetAtCurrentScopeAsync(userId, cancellationToken);

        // A copy: callers must not change the cached set
        return new HashSet<string>(permissions.Allowed, StringComparer.Ordinal);
    }

    /// <inheritdoc />
    public async Task<PermissionSummaryDto> GetPermissionSummaryAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        if (userId == Guid.Empty)
        {
            return new PermissionSummaryDto(false, []);
        }

        if (await IsSystemAdminAsync(userId, cancellationToken))
        {
            return new PermissionSummaryDto(true, []);
        }

        // An Admin counted at the current scope: no Deny of their own scope applies to them (GU-103 D5)
        var permissions = await GetAtCurrentScopeAsync(userId, cancellationToken);
        if (permissions.AllowAll)
        {
            return new PermissionSummaryDto(true, []);
        }

        return new PermissionSummaryDto(
            false,
            permissions.Allowed.Order(StringComparer.Ordinal).ToList(),
            permissions.Denied.Order(StringComparer.Ordinal).ToList());
    }

    /// <inheritdoc />
    public async Task<bool> HasPermissionAtScopeAsync(Guid userId, string permissionKey, ScopeRef scope, CancellationToken cancellationToken = default)
        => await GetDecisionAtScopeAsync(userId, permissionKey, scope, cancellationToken) == EffectiveDecision.Allowed;

    /// <inheritdoc />
    public async Task<EffectiveDecision> GetDecisionAtScopeAsync(Guid userId, string permissionKey, ScopeRef scope, CancellationToken cancellationToken = default)
    {
        if (userId == Guid.Empty)
        {
            return EffectiveDecision.NotGranted;
        }

        // A System Admin is never restricted (D18) and never cached as a set
        if (await IsSystemAdminAsync(userId, cancellationToken))
        {
            return EffectiveDecision.Allowed;
        }

        var permissions = await GetCachedAsync(userId, scope, cancellationToken);
        return permissions.Decide(permissionKey);
    }

    /// <inheritdoc />
    public async Task<EffectivePermissionsReport> GetEffectivePermissionsAsync(Guid userId, ScopeRef scope, CancellationToken cancellationToken = default)
    {
        if (userId == Guid.Empty)
        {
            return new EffectivePermissionsReport(false, null, [], EffectivePermissions.None);
        }

        var isSystemAdmin = await IsSystemAdminAsync(userId, cancellationToken);
        var chain = await _chains.GetChainAsync(scope, cancellationToken);
        if (chain is null)
        {
            return new EffectivePermissionsReport(isSystemAdmin, null, [], EffectivePermissions.None);
        }

        var levels = await LevelsByIdAsync(cancellationToken);
        var counted = CountedScopes.Of(chain, levels);
        if (isSystemAdmin)
        {
            return new EffectivePermissionsReport(true, chain, counted, EffectivePermissions.None);
        }

        var grants = await ReadGrantsAsync(userId, chain, counted, levels, cancellationToken);
        var permissions = grants is { Success: true, Data: not null }
            ? PermissionEvaluator.Evaluate(grants.Data)
            : EffectivePermissions.None;
        return new EffectivePermissionsReport(false, chain, counted, permissions);
    }

    /// <inheritdoc />
    public Task<bool> IsSystemAdminAsync(Guid userId, CancellationToken cancellationToken = default)
        => userId == Guid.Empty
            ? Task.FromResult(false)
            : _userRoleRepository.IsSystemAdminAsync(userId, cancellationToken);

    /// <inheritdoc />
    public async Task<IReadOnlyList<Guid>> GetRoleIdsAtScopeAsync(Guid userId, ScopeRef scope, CancellationToken cancellationToken = default)
    {
        if (userId == Guid.Empty)
        {
            return [];
        }

        var permissions = await GetCachedAsync(userId, scope, cancellationToken);
        return permissions.Grants.Select(g => g.RoleId).Distinct().ToList();
    }

    /// <summary>
    /// The user's effective permissions at the current scope; nothing when there is no current scope
    /// (the levels are not synced yet).
    /// </summary>
    private async Task<EffectivePermissions> GetAtCurrentScopeAsync(Guid userId, CancellationToken cancellationToken)
    {
        if (userId == Guid.Empty)
        {
            return EffectivePermissions.None;
        }

        var scope = await _currentScope.GetAsync(cancellationToken);
        return scope is { } current
            ? await GetCachedAsync(userId, current, cancellationToken)
            : EffectivePermissions.None;
    }

    /// <summary>
    /// The cached effective permissions at <paramref name="scope"/>, or freshly read and cached when the
    /// entry is missing or any version (the user's, or a chain scope's) has moved on. Nothing for an
    /// unknown scope or a broken chain.
    /// </summary>
    private async Task<EffectivePermissions> GetCachedAsync(Guid userId, ScopeRef scope, CancellationToken cancellationToken)
    {
        var chain = await _chains.GetChainAsync(scope, cancellationToken);
        if (chain is null)
        {
            return EffectivePermissions.None;
        }

        // Read the versions before loading: a change saved while this load runs bumps one of them, so
        // the entry stored below is already stale and the next request reloads (GU-96)
        var cacheKey = PermissionCacheKeys.For(userId, scope.ScopeId);
        var userVersion = _versions.CurrentUser(userId);
        var scopeVersions = chain.Nodes.Select(n => _versions.Current(n.Scope.ScopeId)).ToList();
        if (_cache.TryGetValue(cacheKey, out CachedPermissions? cached)
            && cached is not null
            && cached.UserVersion == userVersion
            && cached.ScopeVersions.SequenceEqual(scopeVersions))
        {
            return cached.Permissions;
        }

        var levels = await LevelsByIdAsync(cancellationToken);
        var grants = await ReadGrantsAsync(userId, chain, CountedScopes.Of(chain, levels), levels, cancellationToken);
        if (grants is not { Success: true, Data: not null })
        {
            // Not cached: a failed read must not stick for the TTL
            _logger.LogWarning("Could not read the permission grants of user {UserId}: {Message}", userId, grants?.Message);
            return EffectivePermissions.None;
        }

        var permissions = PermissionEvaluator.Evaluate(grants.Data);
        _cache.Set(
            cacheKey,
            new CachedPermissions(userVersion, scopeVersions, permissions),
            new MemoryCacheEntryOptions
            {
                AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(_options.PermissionCacheTtlMinutes)
            });

        return permissions;
    }

    /// <summary>
    /// The grants at the counted scopes with the implicit roles of the candidates (GU-116), in one query.
    /// </summary>
    private Task<OperationResult<List<ScopedGrantDto>>> ReadGrantsAsync(
        Guid userId, ScopeChain chain, IReadOnlyList<ScopeRef> counted, IReadOnlyDictionary<Guid, ScopeLevelDto> levels, CancellationToken cancellationToken)
        => _userRoleRepository.GetScopedGrantsAsync(
            userId, counted.Select(s => s.ScopeId).ToList(), ImplicitGrantCandidates.Of(chain, levels), cancellationToken);

    private async Task<IReadOnlyDictionary<Guid, ScopeLevelDto>> LevelsByIdAsync(CancellationToken cancellationToken)
        => (await _levels.GetAllAsync(cancellationToken)).ToDictionary(l => l.Id);
}
