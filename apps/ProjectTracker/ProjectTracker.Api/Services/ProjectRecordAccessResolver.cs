using GroundUp.Core.Abstractions;
using GroundUp.Core.Security;

namespace ProjectTracker.Api.Services;

/// <summary>
/// The auth module's record access with Project Tracker's project rule (GU-40, <see cref="ProjectAccess"/>): someone
/// who holds <c>auth.scopes.delegate</c> in the organization counts as holding a project's permissions (for its issues
/// and for the grants on its areas), as the service checks do, so the issues the service lets them list are not then
/// filtered away. It adds the feature only: their pair keys stay those of their real roles, so a restricted area still
/// needs a grant to one of them (D9). A scope whose data could not be read stays failed closed.
/// </summary>
public sealed class ProjectRecordAccessResolver : IRecordAccessResolver
{
    private readonly IRecordAccessResolver _inner;
    private readonly ProjectAccess _projectAccess;
    private readonly IRecordAccessScope _accessScope;
    private readonly ICurrentUser _currentUser;
    private readonly Dictionary<Guid, bool> _delegates = [];

    public ProjectRecordAccessResolver(IRecordAccessResolver inner, ProjectAccess projectAccess, IRecordAccessScope accessScope, ICurrentUser currentUser)
    {
        _inner = inner;
        _projectAccess = projectAccess;
        _accessScope = accessScope;
        _currentUser = currentUser;
    }

    /// <inheritdoc />
    public async Task<RecordAccess> ResolveAsync(
        string permissionKey,
        IReadOnlyCollection<GroundUp.Core.Scopes.ScopeRef> scopes,
        Guid? userId = null,
        CancellationToken cancellationToken = default)
    {
        var access = await _inner.ResolveAsync(permissionKey, scopes, userId, cancellationToken);
        if (access.Scopes.All(s => s.FeatureHeld || s.Unreadable))
            return access;

        var user = userId ?? _accessScope.Current?.UserId ?? _currentUser.UserId;
        if (user == Guid.Empty || !await MayDelegateAsync(user, cancellationToken))
            return access;

        return access with
        {
            Scopes = access.Scopes.Select(s => s.FeatureHeld || s.Unreadable ? s : s with { FeatureHeld = true }).ToList()
        };
    }

    private async Task<bool> MayDelegateAsync(Guid user, CancellationToken cancellationToken)
    {
        if (!_delegates.TryGetValue(user, out var may))
        {
            may = await _projectAccess.MayDelegateAsync(user, cancellationToken);
            _delegates[user] = may;
        }

        return may;
    }
}
