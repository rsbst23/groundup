using GroundUp.Core.Abstractions;

namespace GroundUp.Services.Events;

/// <summary>The default <see cref="IEventsAuthorizer"/> (GU-125): every event, for apps without the auth module. The auth module replaces it.</summary>
public sealed class AllowAllEventsAuthorizer : IEventsAuthorizer
{
    /// <inheritdoc />
    public Task<EventsAccess> AccessAsync(string permissionKey, CancellationToken cancellationToken = default)
        => Task.FromResult(EventsAccess.Everything);
}