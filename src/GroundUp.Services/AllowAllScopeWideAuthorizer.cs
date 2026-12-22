using GroundUp.Core.Abstractions;

namespace GroundUp.Services;

/// <summary>The default <see cref="IScopeWideAuthorizer"/> (GU-125, GU-39): everything (every event, every audit entry), for apps without the auth module. The auth module replaces it.</summary>
public sealed class AllowAllScopeWideAuthorizer : IScopeWideAuthorizer
{
    /// <inheritdoc />
    public Task<ScopeWideAccess> AccessAsync(string permissionKey, CancellationToken cancellationToken = default)
        => Task.FromResult(ScopeWideAccess.Everything);
}