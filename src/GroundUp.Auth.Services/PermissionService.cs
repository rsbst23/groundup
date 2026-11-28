using GroundUp.Auth.Core;
using GroundUp.Auth.Core.Dtos;
using GroundUp.Auth.Data.Abstractions;
using GroundUp.Auth.Services.Configuration;
using GroundUp.Core.Abstractions;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace GroundUp.Auth.Services;

/// <summary>
/// Resolves a user's effective permissions and caches them (GU-96, GU-103).
/// <para>
/// The grants (roles, their policies, the permissions and effects) of a chain of tenants are read in
/// one query and evaluated by <see cref="PermissionEvaluator"/>: an explicit Deny wins over any Allow,
/// a TenantAdmin allows every key, and a Deny from a tenant where the user is TenantAdmin does not
/// apply. For the current tenant the chain is that tenant alone; the hierarchy check uses the tenant
/// and its parents. SuperAdmin is allowed everything and never restricted, checked before the cache.
/// </para>
/// <para>
/// Cached per user and tenant (and per user and chain), versioned by tenant and by user
/// (<see cref="PermissionCacheVersions"/>), with the configured TTL. The cache is per process.
/// </para>
/// </summary>
public sealed class PermissionService : IPermissionService
{
    /// <summary>How long a tenant's chain of parents is cached (it never changes once the tenant exists).</summary>
    internal static readonly TimeSpan ChainCacheDuration = TimeSpan.FromHours(6);

    private readonly IUserRoleRepository _userRoleRepository;
    private readonly ITenantAncestryQuery _ancestry;
    private readonly ITenantContext _tenantContext;
    private readonly IMemoryCache _cache;
    private readonly AuthOptions _options;
    private readonly PermissionCacheVersions _versions;
    private readonly ILogger<PermissionService> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="PermissionService"/> class.
    /// </summary>
    /// <param name="userRoleRepository">Repository for user-role assignments and grants.</param>
    /// <param name="ancestry">Reads a tenant's chain of parents.</param>
    /// <param name="tenantContext">The current tenant context.</param>
    /// <param name="cache">In-memory cache for resolved permissions.</param>
    /// <param name="options">Auth configuration options.</param>
    /// <param name="versions">
    /// The per-tenant and per-user cache versions (a singleton registered by <c>AddGroundUpAuth</c>).
    /// When not given, a private instance is used, so nothing ever makes cached entries stale before the TTL.
    /// </param>
    /// <param name="logger">Logger; optional.</param>
    public PermissionService(
        IUserRoleRepository userRoleRepository,
        ITenantAncestryQuery ancestry,
        ITenantContext tenantContext,
        IMemoryCache cache,
        IOptions<AuthOptions> options,
        PermissionCacheVersions? versions = null,
        ILogger<PermissionService>? logger = null)
    {
        _userRoleRepository = userRoleRepository;
        _ancestry = ancestry;
        _tenantContext = tenantContext;
        _cache = cache;
        _options = options.Value;
        _versions = versions ?? new PermissionCacheVersions();
        _logger = logger ?? NullLogger<PermissionService>.Instance;
    }

    /// <inheritdoc />
    public async Task<bool> HasPermissionAsync(Guid userId, string permissionKey, CancellationToken cancellationToken = default)
    {
        // SuperAdmin is never restricted (GU-103 D4) and never cached as a set
        if (await IsSuperAdminAsync(userId, cancellationToken))
            return true;

        var permissions = await GetCurrentAsync(userId, cancellationToken);
        return permissions.Holds(permissionKey);
    }

    /// <inheritdoc />
    public async Task<bool> HasAnyPermissionAsync(Guid userId, IEnumerable<string> permissionKeys, CancellationToken cancellationToken = default)
    {
        if (await IsSuperAdminAsync(userId, cancellationToken))
            return true;

        var permissions = await GetCurrentAsync(userId, cancellationToken);
        return permissionKeys.Any(permissions.Holds);
    }

    /// <inheritdoc />
    public async Task<HashSet<string>> GetUserPermissionsAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var permissions = await GetCurrentAsync(userId, cancellationToken);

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

        if (await IsSuperAdminAsync(userId, cancellationToken))
        {
            return new PermissionSummaryDto(true, []);
        }

        // Without a tenant only system roles could grant anything, and only SuperAdmin has one
        if (_tenantContext.TenantId == Guid.Empty)
        {
            return new PermissionSummaryDto(false, []);
        }

        // A TenantAdmin of the current tenant: no Deny of this tenant applies to them (GU-103 D5)
        var permissions = await GetCurrentAsync(userId, cancellationToken);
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
    public async Task<bool> HasPermissionForTenantAsync(Guid userId, string permissionKey, Guid tenantId, CancellationToken cancellationToken = default)
    {
        if (userId == Guid.Empty || tenantId == Guid.Empty)
        {
            return false;
        }

        if (await IsSuperAdminAsync(userId, cancellationToken))
        {
            return true;
        }

        var chain = await GetChainAsync(tenantId, cancellationToken);
        if (chain is null)
        {
            return false;
        }

        var permissions = await GetCachedAsync(userId, PermissionCacheKeys.ForChain(userId, tenantId), chain, cancellationToken);
        return permissions.Holds(permissionKey);
    }

    /// <inheritdoc />
    public async Task<EffectivePermissionsReport> GetEffectivePermissionsAsync(Guid userId, Guid tenantId, CancellationToken cancellationToken = default)
    {
        var emptyChain = new TenantChainDto([], true);
        if (userId == Guid.Empty || tenantId == Guid.Empty)
        {
            return new EffectivePermissionsReport(false, emptyChain, EffectivePermissions.None);
        }

        var isSuperAdmin = await IsSuperAdminAsync(userId, cancellationToken);

        var chainResult = await _ancestry.GetChainAsync(tenantId, cancellationToken);
        if (!chainResult.Success || chainResult.Data is null)
        {
            return new EffectivePermissionsReport(isSuperAdmin, emptyChain, EffectivePermissions.None);
        }

        var chain = chainResult.Data;
        if (isSuperAdmin || chain.TenantIds.Count == 0 || !chain.IsComplete)
        {
            return new EffectivePermissionsReport(isSuperAdmin, chain, EffectivePermissions.None);
        }

        var grants = await _userRoleRepository.GetGrantsAsync(userId, chain.TenantIds, cancellationToken);
        var permissions = grants is { Success: true, Data: not null }
            ? PermissionEvaluator.Evaluate(grants.Data)
            : EffectivePermissions.None;
        return new EffectivePermissionsReport(false, chain, permissions);
    }

    /// <inheritdoc />
    public async Task<bool> HasSystemRoleAsync(Guid userId, string roleName, CancellationToken cancellationToken = default)
    {
        var systemRolesResult = await _userRoleRepository.GetSystemRolesForUserAsync(userId, cancellationToken);
        if (!systemRolesResult.Success || systemRolesResult.Data is null)
        {
            return false;
        }

        return systemRolesResult.Data.Any(r =>
            string.Equals(r.RoleName, roleName, StringComparison.OrdinalIgnoreCase));
    }

    /// <inheritdoc />
    public async Task<bool> HasAnySystemRoleAsync(Guid userId, IEnumerable<string> roleNames, CancellationToken cancellationToken = default)
    {
        var systemRolesResult = await _userRoleRepository.GetSystemRolesForUserAsync(userId, cancellationToken);
        if (!systemRolesResult.Success || systemRolesResult.Data is null)
        {
            return false;
        }

        var roleNameSet = new HashSet<string>(roleNames, StringComparer.OrdinalIgnoreCase);
        return systemRolesResult.Data.Any(r => r.RoleName is not null && roleNameSet.Contains(r.RoleName));
    }

    /// <summary>
    /// Determines whether the user holds the SuperAdmin system role.
    /// SuperAdmin bypasses all permission checks everywhere (global) and is never restricted by a Deny.
    /// </summary>
    private async Task<bool> IsSuperAdminAsync(Guid userId, CancellationToken cancellationToken)
    {
        var systemRolesResult = await _userRoleRepository.GetSystemRolesForUserAsync(userId, cancellationToken);
        if (systemRolesResult is null || !systemRolesResult.Success || systemRolesResult.Data is null)
            return false;

        return systemRolesResult.Data.Any(r =>
            string.Equals(r.RoleName, AuthRoleNames.SuperAdmin, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// The user's effective permissions in the current tenant (the chain is the tenant alone).
    /// Nothing without a current tenant.
    /// </summary>
    private Task<EffectivePermissions> GetCurrentAsync(Guid userId, CancellationToken cancellationToken)
    {
        var tenantId = _tenantContext.TenantId;
        if (tenantId == Guid.Empty)
        {
            return Task.FromResult(EffectivePermissions.None);
        }

        return GetCachedAsync(userId, PermissionCacheKeys.For(userId, tenantId), [tenantId], cancellationToken);
    }

    /// <summary>
    /// The cached effective permissions under <paramref name="cacheKey"/>, or freshly read and cached
    /// when the entry is missing or any version (the user's, or a chain tenant's) has moved on.
    /// </summary>
    private async Task<EffectivePermissions> GetCachedAsync(
        Guid userId, string cacheKey, IReadOnlyList<Guid> chain, CancellationToken cancellationToken)
    {
        // Read the versions before loading: a change saved while this load runs bumps one of them, so
        // the entry stored below is already stale and the next request reloads (GU-96)
        var userVersion = _versions.CurrentUser(userId);
        var tenantVersions = chain.Select(_versions.Current).ToList();
        if (_cache.TryGetValue(cacheKey, out CachedPermissions? cached)
            && cached is not null
            && cached.UserVersion == userVersion
            && cached.TenantVersions.SequenceEqual(tenantVersions))
        {
            return cached.Permissions;
        }

        var grants = await _userRoleRepository.GetGrantsAsync(userId, chain, cancellationToken);
        if (grants is not { Success: true, Data: not null })
        {
            // Not cached: a failed read must not stick for the TTL
            _logger.LogWarning("Could not read the permission grants of user {UserId}: {Message}", userId, grants?.Message);
            return EffectivePermissions.None;
        }

        var permissions = PermissionEvaluator.Evaluate(grants.Data);
        _cache.Set(
            cacheKey,
            new CachedPermissions(userVersion, tenantVersions, permissions),
            new MemoryCacheEntryOptions
            {
                AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(_options.PermissionCacheTtlMinutes)
            });

        return permissions;
    }

    /// <summary>
    /// The tenant and its parents, cached; null for an unknown tenant, a failed read, or a chain that
    /// stopped at the depth limit (logged as a warning).
    /// </summary>
    private async Task<IReadOnlyList<Guid>?> GetChainAsync(Guid tenantId, CancellationToken cancellationToken)
    {
        var cacheKey = PermissionCacheKeys.TenantChain(tenantId);
        if (!_cache.TryGetValue(cacheKey, out TenantChainDto? chain) || chain is null)
        {
            var result = await _ancestry.GetChainAsync(tenantId, cancellationToken);
            if (!result.Success || result.Data is null)
            {
                return null;
            }

            chain = result.Data;
            if (chain.TenantIds.Count > 0)
            {
                _cache.Set(cacheKey, chain, new MemoryCacheEntryOptions { AbsoluteExpirationRelativeToNow = ChainCacheDuration });
            }
        }

        if (chain.TenantIds.Count == 0)
        {
            return null;
        }

        if (!chain.IsComplete)
        {
            _logger.LogWarning(
                "The parent chain of tenant {TenantId} is deeper than {MaxDepth} levels or has a cycle; permission refused",
                tenantId, ITenantAncestryQuery.MaxDepth);
            return null;
        }

        return chain.TenantIds;
    }
}
