namespace GroundUp.Core.Abstractions;

/// <summary>
/// Decides how much of something kept for the whole system the caller may see or change, by a permission key
/// (GU-125, GU-39): all of it (the key held at the system), one organization's part (held at the request's
/// organization), or none. Used for the stored events (<c>events.read</c>, <c>events.retry</c>) and the audit log
/// (<c>audit.read</c>). The default allows everything, so an app without the auth module keeps working; the auth
/// module's checks the key.
/// </summary>
public interface IScopeWideAuthorizer
{
    /// <summary>What the caller holds <paramref name="permissionKey"/> for.</summary>
    /// <param name="permissionKey">The key, for example <c>events.read</c>.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task<ScopeWideAccess> AccessAsync(string permissionKey, CancellationToken cancellationToken = default);
}