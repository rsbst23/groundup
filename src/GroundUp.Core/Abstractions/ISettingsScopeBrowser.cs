using GroundUp.Core.Scopes;

namespace GroundUp.Core.Abstractions;

/// <summary>
/// The children of a scope that the caller is a member of (GU-91), for the settings tree when the
/// caller may not see every child (<see cref="ISettingsAuthorizer.SeesAllChildrenAsync"/>). The auth
/// module answers from the caller's memberships; without it nothing is listed (everyone sees every
/// child then).
/// </summary>
public interface ISettingsScopeBrowser
{
    /// <summary>The caller's children of <paramref name="parent"/> at <paramref name="childLevelKey"/>, all of them (a caller has few).</summary>
    /// <param name="parent">The parent scope.</param>
    /// <param name="parentLevelKey">The parent's level key.</param>
    /// <param name="childLevelKey">The children's level key.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task<IReadOnlyList<ScopeNodeInfo>> ListMemberChildrenAsync(
        ScopeRef parent, string parentLevelKey, string childLevelKey, CancellationToken cancellationToken = default);
}