using GroundUp.Core.Dtos.Settings;
using GroundUp.Core.Models;
using GroundUp.Core.Results;

namespace GroundUp.Core.Abstractions;

/// <summary>
/// A setting over the scope tree (GU-91): its values along the request's scope chain, and per child
/// below it, with what the caller may read and change. Checked through <see cref="ISettingsAuthorizer"/>.
/// </summary>
public interface ISettingsTreeService
{
    /// <summary>
    /// The setting along the request's chain, System first. 403 without read rights at the request's
    /// scope; 404 for an unknown key.
    /// </summary>
    /// <param name="key">The setting key.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task<OperationResult<SettingChainDto>> GetChainAsync(string key, CancellationToken cancellationToken = default);

    /// <summary>
    /// A page of the children of a scope at or below the request's scope, at one child level, with the
    /// setting's value for each. Search matches the name. With <paramref name="overridesOnly"/>, only
    /// children with their own value. 404 for a parent outside the request's subtree.
    /// </summary>
    /// <param name="key">The setting key.</param>
    /// <param name="parentLevelKey">The parent's level key.</param>
    /// <param name="parentScopeId">The parent's id.</param>
    /// <param name="childLevelKey">The children's level key.</param>
    /// <param name="filter">Paging and search.</param>
    /// <param name="overridesOnly">Only children with their own value.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task<OperationResult<PaginatedData<SettingNodeDto>>> GetChildrenAsync(
        string key, string parentLevelKey, Guid parentScopeId, string childLevelKey, FilterParams filter, bool overridesOnly,
        CancellationToken cancellationToken = default);
}