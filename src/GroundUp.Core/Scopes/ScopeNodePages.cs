using GroundUp.Core.Models;

namespace GroundUp.Core.Scopes;

/// <summary>
/// Helpers for the pages <see cref="Abstractions.IScopeHierarchy.GetChildrenAsync"/> returns.
/// </summary>
public static class ScopeNodePages
{
    /// <summary>An empty page with the filter's paging.</summary>
    /// <param name="filter">The request's paging.</param>
    public static PaginatedData<ScopeNodeInfo> Empty(PaginationParams filter)
        => From([], 0, filter);

    /// <summary>A page of <paramref name="items"/> out of <paramref name="totalRecords"/>.</summary>
    /// <param name="items">The items on this page.</param>
    /// <param name="totalRecords">The number of matching scopes on every page.</param>
    /// <param name="filter">The request's paging.</param>
    public static PaginatedData<ScopeNodeInfo> From(List<ScopeNodeInfo> items, int totalRecords, PaginationParams filter)
        => new()
        {
            Items = items,
            PageNumber = filter.PageNumber,
            PageSize = filter.PageSize,
            TotalRecords = totalRecords
        };
}
