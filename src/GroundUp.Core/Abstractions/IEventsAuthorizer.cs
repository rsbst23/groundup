namespace GroundUp.Core.Abstractions;

/// <summary>
/// Decides which stored events the caller may see or retry (GU-125). The default allows everything, so an app without
/// the auth module keeps working; the auth module's checks <c>events.read</c> and <c>events.retry</c> at the system
/// (every event) and at the request's organization (its events).
/// </summary>
public interface IEventsAuthorizer
{
    /// <summary>The events the caller holds <paramref name="permissionKey"/> for.</summary>
    /// <param name="permissionKey">A key of <c>EventsPermissionKeys</c>.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task<EventsAccess> AccessAsync(string permissionKey, CancellationToken cancellationToken = default);
}