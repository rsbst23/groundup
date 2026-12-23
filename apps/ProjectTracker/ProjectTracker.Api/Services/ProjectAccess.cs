using GroundUp.Auth.Core;
using GroundUp.Auth.Services;
using GroundUp.Core.Abstractions;
using GroundUp.Core.Results;
using GroundUp.Core.Scopes;
using ProjectTracker.Api.Permissions;
using ProjectTracker.Api.Scopes;

namespace ProjectTracker.Api.Services;

/// <summary>
/// The permission rule of everything inside a project (GU-113, GU-92): a key passes for someone who holds it at
/// the project, or who holds <c>auth.scopes.delegate</c> in the organization (they could give themselves a role in
/// the project anyway, as the project level does not inherit roles). Checked at the project the data belongs to,
/// whatever scope the request names. Shared by the project and issue services, which are the security boundary.
/// </summary>
public sealed class ProjectAccess
{
    private readonly IPermissionService _permissions;
    private readonly ICurrentUser _currentUser;
    private readonly ITenantContext _tenantContext;
    private readonly IScopeLevelRegistry _levels;

    public ProjectAccess(IPermissionService permissions, ICurrentUser currentUser, ITenantContext tenantContext, IScopeLevelRegistry levels)
    {
        _permissions = permissions;
        _currentUser = currentUser;
        _tenantContext = tenantContext;
        _levels = levels;
    }

    /// <summary>The project's scope, or null when the Project level is not registered.</summary>
    public async Task<ScopeRef?> ScopeOfAsync(Guid projectId, CancellationToken ct = default)
        => await _levels.GetAsync(ProjectScopeHierarchy.Key, ct) is { } level ? new ScopeRef(level.Id, projectId) : null;

    /// <summary>Whether the caller holds <paramref name="key"/> at the project, or may delegate in the organization.</summary>
    public async Task<bool> CanAsync(string key, Guid projectId, CancellationToken ct = default)
    {
        var scope = await ScopeOfAsync(projectId, ct);
        if (scope is null)
            return false;
        if (await _permissions.HasPermissionAtScopeAsync(_currentUser.UserId, key, scope.Value, ct))
            return true;
        return await MayDelegateAsync(_currentUser.UserId, ct);
    }

    /// <summary>Whether <paramref name="userId"/> holds <c>auth.scopes.delegate</c> in the current organization.</summary>
    public async Task<bool> MayDelegateAsync(Guid userId, CancellationToken ct = default)
    {
        var tenant = _tenantContext.TenantId != Guid.Empty && await _levels.GetAsync(ScopeLevelKeys.Tenant, ct) is { } tenantLevel
            ? new ScopeRef(tenantLevel.Id, _tenantContext.TenantId)
            : (ScopeRef?)null;
        return tenant is not null
            && await _permissions.HasPermissionAtScopeAsync(userId, PermissionKeysAuth.ScopesDelegate, tenant.Value, ct);
    }

    /// <summary>
    /// Null when the caller holds <paramref name="key"/> at the project; otherwise the refusal: <c>404</c> for someone who
    /// may not even <paramref name="readKey"/> there (so a project or issue they may not see does not show), <c>403</c>
    /// naming the key for someone who may.
    /// </summary>
    public async Task<OperationResult<T>?> DeniedAsync<T>(string key, string readKey, Guid projectId, CancellationToken ct = default)
    {
        if (await CanAsync(key, projectId, ct))
            return null;
        return key != readKey && await CanAsync(readKey, projectId, ct)
            ? Refusal<T>(key)
            : OperationResult<T>.NotFound();
    }

    /// <summary>403 <c>PERMISSION_REQUIRED</c> naming the key, as the framework's authorization proxy does.</summary>
    public static OperationResult<T> Refusal<T>(string key)
        => OperationResult<T>.Fail($"You need the permission {key}.", 403, GroundUp.Core.ErrorCodes.PermissionRequired, [key]);
}
