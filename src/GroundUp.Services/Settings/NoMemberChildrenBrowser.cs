using GroundUp.Core.Abstractions;
using GroundUp.Core.Scopes;

namespace GroundUp.Services.Settings;

/// <summary>
/// Default <see cref="ISettingsScopeBrowser"/> without the auth module: there are no memberships, and
/// <see cref="AllowAllSettingsAuthorizer"/> lets everyone see every child, so nothing is listed here.
/// </summary>
public sealed class NoMemberChildrenBrowser : ISettingsScopeBrowser
{
    /// <inheritdoc />
    public Task<IReadOnlyList<ScopeNodeInfo>> ListMemberChildrenAsync(
        ScopeRef parent, string parentLevelKey, string childLevelKey, CancellationToken cancellationToken = default)
        => Task.FromResult<IReadOnlyList<ScopeNodeInfo>>([]);
}