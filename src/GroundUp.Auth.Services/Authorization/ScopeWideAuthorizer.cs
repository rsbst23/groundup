using GroundUp.Core.Abstractions;
using GroundUp.Core.Scopes;

namespace GroundUp.Auth.Services.Authorization;

/// <summary>
/// The auth module's <see cref="IScopeWideAuthorizer"/> (GU-125, GU-39): a System Admin, or someone holding the key at
/// the system, gets everything (every event, every audit entry); someone holding it at the request's organization
/// (Tenant Admins do) gets that organization's; anyone else, or no signed-in user, nothing. The system's own (no
/// organization) only with the first.
/// </summary>
public sealed class ScopeWideAuthorizer : IScopeWideAuthorizer
{
    private readonly ICurrentUser _currentUser;
    private readonly ITenantContext _tenantContext;
    private readonly IPermissionService _permissions;
    private readonly IScopeLevelRegistry _levels;

    /// <summary>Creates the authorizer.</summary>
    public ScopeWideAuthorizer(ICurrentUser currentUser, ITenantContext tenantContext, IPermissionService permissions, IScopeLevelRegistry levels)
    {
        _currentUser = currentUser;
        _tenantContext = tenantContext;
        _permissions = permissions;
        _levels = levels;
    }

    /// <inheritdoc />
    public async Task<ScopeWideAccess> AccessAsync(string permissionKey, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(permissionKey);
        var userId = _currentUser.UserId;
        if (userId == Guid.Empty)
            return ScopeWideAccess.None;
        if (await _permissions.IsSystemAdminAsync(userId, cancellationToken))
            return ScopeWideAccess.Everything;
        if (await _levels.GetAsync(ScopeLevelKeys.System, cancellationToken) is { } system
            && await _permissions.HasPermissionAtScopeAsync(userId, permissionKey, new ScopeRef(system.Id, ScopeIds.System), cancellationToken))
            return ScopeWideAccess.Everything;

        var tenantId = _tenantContext.TenantId;
        if (tenantId != Guid.Empty
            && await _levels.GetAsync(ScopeLevelKeys.Tenant, cancellationToken) is { } tenant
            && await _permissions.HasPermissionAtScopeAsync(userId, permissionKey, new ScopeRef(tenant.Id, tenantId), cancellationToken))
            return ScopeWideAccess.Of(tenantId);
        return ScopeWideAccess.None;
    }
}