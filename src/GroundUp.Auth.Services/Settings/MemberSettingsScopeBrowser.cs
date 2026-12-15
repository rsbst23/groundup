using GroundUp.Auth.Services.Scopes;
using GroundUp.Core.Abstractions;
using GroundUp.Core.Models;
using GroundUp.Core.Scopes;

namespace GroundUp.Auth.Services.Settings;

/// <summary>
/// <see cref="ISettingsScopeBrowser"/> through the scope directory the scope picker uses (GU-91,
/// GU-105): the children of a scope the caller may open, one page per call, paged in the hierarchy's
/// store (GU-116).
/// </summary>
public sealed class MemberSettingsScopeBrowser : ISettingsScopeBrowser
{
    private readonly IScopeDirectoryService _directory;

    /// <summary>Initializes a new instance of the <see cref="MemberSettingsScopeBrowser"/> class.</summary>
    /// <param name="directory">The scope directory.</param>
    public MemberSettingsScopeBrowser(IScopeDirectoryService directory)
    {
        _directory = directory;
    }

    /// <inheritdoc />
    public async Task<PaginatedData<ScopeNodeInfo>> ListMemberChildrenAsync(
        ScopeRef parent,
        string parentLevelKey,
        string childLevelKey,
        FilterParams filter,
        IReadOnlyCollection<Guid>? onlyScopeIds = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(filter);
        var result = await _directory.ListChildrenAsync(parentLevelKey, parent.ScopeId, childLevelKey, filter, onlyScopeIds, cancellationToken);
        if (!result.Success || result.Data is null)
        {
            return ScopeNodePages.Empty(filter);
        }

        var page = result.Data;
        return new PaginatedData<ScopeNodeInfo>
        {
            Items = page.Items.Select(i => new ScopeNodeInfo(i.ScopeId, i.Name, parentLevelKey, parent.ScopeId)).ToList(),
            PageNumber = page.PageNumber,
            PageSize = page.PageSize,
            TotalRecords = page.TotalRecords
        };
    }
}
