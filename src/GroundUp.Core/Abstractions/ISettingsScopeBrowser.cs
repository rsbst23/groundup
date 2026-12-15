using GroundUp.Core.Models;
using GroundUp.Core.Scopes;

namespace GroundUp.Core.Abstractions;

/// <summary>
/// The children of a scope that the caller may open (GU-91, GU-116), for the settings tree when the
/// caller may not see every child (<see cref="ISettingsAuthorizer.SeesAllChildrenAsync"/>). The auth
/// module answers from the caller's memberships and the scopes' implicit roles; without it nothing is
/// listed (everyone sees every child then).
/// </summary>
public interface ISettingsScopeBrowser
{
    /// <summary>
    /// A page of the caller's children of <paramref name="parent"/> at <paramref name="childLevelKey"/>,
    /// ordered by name; <see cref="FilterParams.SearchTerm"/> matches the name. Paged, searched and
    /// counted in the hierarchy's store, so the cost does not grow with the number of children.
    /// </summary>
    /// <param name="parent">The parent scope.</param>
    /// <param name="parentLevelKey">The parent's level key.</param>
    /// <param name="childLevelKey">The children's level key.</param>
    /// <param name="filter">Paging and search.</param>
    /// <param name="onlyScopeIds">When given, keep only these children (for example the ones with a value); null for all.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task<PaginatedData<ScopeNodeInfo>> ListMemberChildrenAsync(
        ScopeRef parent,
        string parentLevelKey,
        string childLevelKey,
        FilterParams filter,
        IReadOnlyCollection<Guid>? onlyScopeIds = null,
        CancellationToken cancellationToken = default);
}
