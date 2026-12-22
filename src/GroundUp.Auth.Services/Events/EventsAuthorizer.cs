using GroundUp.Core.Abstractions;
using GroundUp.Core.Scopes;

namespace GroundUp.Auth.Services.Events;

/// <summary>
/// The auth module's <see cref="IEventsAuthorizer"/> (GU-125): a System Admin, or someone holding the key at the system,
/// sees every event; someone holding it at the request's organization (Tenant Admins do) sees that organization's;
/// anyone else, or no signed-in user, none. System events (no organization) only with the first.
/// </summary>
public sealed class EventsAuthorizer : IEventsAuthorizer
{
    private readonly ICurrentUser _currentUser;
    private readonly ITenantContext _tenantContext;
    private readonly IPermissionService _permissions;
    private readonly IScopeLevelRegistry _levels;

    /// <summary>Creates the authorizer.</summary>
    public EventsAuthorizer(ICurrentUser currentUser, ITenantContext tenantContext, IPermissionService permissions, IScopeLevelRegistry levels)
    {
        _currentUser = currentUser;
        _tenantContext = tenantContext;
        _permissions = permissions;
        _levels = levels;
    }

    /// <inheritdoc />
    public async Task<EventsAccess> AccessAsync(string permissionKey, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(permissionKey);
        var userId = _currentUser.UserId;
        if (userId == Guid.Empty)
            return EventsAccess.None;
        if (await _permissions.IsSystemAdminAsync(userId, cancellationToken))
            return EventsAccess.Everything;
        if (await _levels.GetAsync(ScopeLevelKeys.System, cancellationToken) is { } system
            && await _permissions.HasPermissionAtScopeAsync(userId, permissionKey, new ScopeRef(system.Id, ScopeIds.System), cancellationToken))
            return EventsAccess.Everything;

        var tenantId = _tenantContext.TenantId;
        if (tenantId != Guid.Empty
            && await _levels.GetAsync(ScopeLevelKeys.Tenant, cancellationToken) is { } tenant
            && await _permissions.HasPermissionAtScopeAsync(userId, permissionKey, new ScopeRef(tenant.Id, tenantId), cancellationToken))
            return EventsAccess.Of(tenantId);
        return EventsAccess.None;
    }
}