using GroundUp.Auth.Data.Abstractions;
using GroundUp.Auth.Data.Postgres;
using GroundUp.Auth.Data.Postgres.Scopes;
using GroundUp.Auth.Services;
using GroundUp.Auth.Services.Configuration;
using GroundUp.Core.Scopes;
using GroundUp.Services.Scopes;
using GroundUp.Tests.Integration.Scopes;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace GroundUp.Tests.Integration.Auth;

/// <summary>
/// Builds a real <see cref="PermissionService"/> over Postgres without a host (GU-105): the System and
/// Tenant levels of <see cref="TestLevels"/>, their hierarchies over <paramref name="context"/>, and a
/// fixed current scope.
/// </summary>
internal static class TestPermissionServices
{
    /// <summary>A permission service whose current scope is <paramref name="currentTenantId"/> (System when empty).</summary>
    public static PermissionService Create(
        AuthDbContext context,
        IUserRoleRepository userRoles,
        Guid currentTenantId,
        IMemoryCache? cache = null,
        PermissionCacheVersions? versions = null,
        int cacheTtlMinutes = 15)
    {
        cache ??= new MemoryCache(new MemoryCacheOptions());
        return new PermissionService(
            userRoles,
            Chains(context, cache),
            TestLevels.Registry,
            new FixedCurrentScope(Scope(currentTenantId)),
            cache,
            Options.Create(new AuthOptions { PermissionCacheTtlMinutes = cacheTtlMinutes }),
            versions);
    }

    /// <summary>The chain service over the System and Tenant hierarchies.</summary>
    public static ScopeChainService Chains(AuthDbContext context, IMemoryCache cache)
        => new(TestLevels.Registry, [new SystemScopeHierarchy(), new TenantScopeHierarchy(context)], cache, NullLogger<ScopeChainService>.Instance);

    /// <summary>A tenant's scope, or System for <see cref="Guid.Empty"/> and <see cref="ScopeIds.System"/>.</summary>
    public static ScopeRef Scope(Guid tenantId)
        => tenantId == Guid.Empty || tenantId == ScopeIds.System
            ? new ScopeRef(TestLevels.SystemId, ScopeIds.System)
            : new ScopeRef(TestLevels.TenantId, tenantId);
}
