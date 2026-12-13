using GroundUp.Auth.Services.Scopes;
using GroundUp.Core.Abstractions;
using GroundUp.Core.Models;
using GroundUp.Core.Scopes;

namespace GroundUp.Auth.Services.Settings;

/// <summary>
/// <see cref="ISettingsScopeBrowser"/> from the caller's memberships (GU-91), through the scope
/// directory the scope picker uses (GU-105): the children of a scope the caller is a member of.
/// </summary>
public sealed class MemberSettingsScopeBrowser : ISettingsScopeBrowser
{
    private const int PageSize = 100;
    private readonly IScopeDirectoryService _directory;

    /// <summary>Initializes a new instance of the <see cref="MemberSettingsScopeBrowser"/> class.</summary>
    /// <param name="directory">The scope directory.</param>
    public MemberSettingsScopeBrowser(IScopeDirectoryService directory)
    {
        _directory = directory;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<ScopeNodeInfo>> ListMemberChildrenAsync(
        ScopeRef parent, string parentLevelKey, string childLevelKey, CancellationToken cancellationToken = default)
    {
        var children = new List<ScopeNodeInfo>();
        for (var page = 1; ; page++)
        {
            var result = await _directory.ListChildrenAsync(
                parentLevelKey, parent.ScopeId, childLevelKey, new FilterParams { PageNumber = page, PageSize = PageSize }, cancellationToken);
            if (!result.Success || result.Data is null)
            {
                return children;
            }

            children.AddRange(result.Data.Items.Select(i => new ScopeNodeInfo(i.ScopeId, i.Name, parentLevelKey, parent.ScopeId)));
            if (page >= result.Data.TotalPages)
            {
                return children;
            }
        }
    }
}