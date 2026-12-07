using GroundUp.Auth.Core;
using GroundUp.Core.Abstractions;
using GroundUp.Core.Scopes;

namespace GroundUp.Auth.Services;

/// <summary>
/// Scope references for code that still works with tenant ids (the GU-105 bridge): a tenant id is a
/// Tenant-level scope, and <see cref="AuthRoleNames.SystemTenantId"/> is the System scope.
/// </summary>
internal static class AuthScopeRefs
{
    /// <summary>
    /// The scope of a tenant id, or the System scope for <see cref="ScopeIds.System"/>. Null when the
    /// level is not registered (levels not synced yet).
    /// </summary>
    public static async Task<ScopeRef?> ForTenantAsync(IScopeLevelRegistry levels, Guid tenantId, CancellationToken cancellationToken)
    {
        var key = tenantId == ScopeIds.System ? ScopeLevelKeys.System : ScopeLevelKeys.Tenant;
        var level = await levels.GetAsync(key, cancellationToken);
        return level is null ? null : new ScopeRef(level.Id, tenantId);
    }
}
