using GroundUp.Auth.Core.Dtos;
using GroundUp.Auth.Data.Abstractions;
using GroundUp.Core.Abstractions;
using GroundUp.Core.Dtos.Scopes;
using GroundUp.Core.Models;
using GroundUp.Core.Scopes;

namespace GroundUp.Auth.Services.Scopes;

/// <summary>
/// The children of a scope that a person may open without managing below it (GU-116 design §4): the
/// ones they are an Active member of, and, when they qualify at the parent, the ones with an implicit
/// role. The hierarchy pages, searches and counts them in its own store, so the cost is a fixed number
/// of queries whatever the number of children. Used by the scope directory and the session's scope
/// listing.
/// </summary>
public sealed class OpenableChildren
{
    private readonly IMembershipRepository _memberships;
    private readonly IScopeImplicitRoleRepository? _implicitRoles;
    private readonly ImplicitAccess? _implicitAccess;

    /// <summary>Initializes a new instance; without the implicit-role parts, only member children are listed.</summary>
    public OpenableChildren(IMembershipRepository memberships, IScopeImplicitRoleRepository? implicitRoles, ImplicitAccess? implicitAccess)
    {
        _memberships = memberships;
        _implicitRoles = implicitRoles;
        _implicitAccess = implicitAccess;
    }

    /// <summary>A page of the children at <paramref name="level"/> the user may open, by name.</summary>
    /// <param name="userId">The user.</param>
    /// <param name="level">The children's level.</param>
    /// <param name="parentChain">The parent scope's chain, the parent first.</param>
    /// <param name="hierarchy">The children level's hierarchy.</param>
    /// <param name="filter">Paging and search.</param>
    /// <param name="onlyScopeIds">When given, keep only these of the openable children; null for all.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    public async Task<PaginatedData<ScopeItemDto>> ListAsync(
        Guid userId,
        ScopeLevelDto level,
        ScopeChain parentChain,
        IScopeHierarchy hierarchy,
        FilterParams filter,
        IReadOnlyCollection<Guid>? onlyScopeIds = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(parentChain);
        ArgumentNullException.ThrowIfNull(hierarchy);
        ArgumentNullException.ThrowIfNull(filter);
        var parent = parentChain.Scope;

        // The hierarchy keeps only the parent's children, so the ids need no parent check here
        var memberships = await _memberships.GetForUserAsync(userId, level.Id, cancellationToken);
        var ids = (memberships.Data ?? []).Where(m => m.IsActive).Select(m => m.ScopeId).ToHashSet();
        if (_implicitAccess is not null && _implicitRoles is not null
            && await _implicitAccess.QualifiesAtAsync(userId, parentChain, cancellationToken))
        {
            ids.UnionWith(await _implicitRoles.GetScopeIdsUnderAsync(parent.Scope.ScopeId, level.Id, cancellationToken));
        }

        if (onlyScopeIds is not null)
        {
            ids.IntersectWith(onlyScopeIds);
        }

        var page = ids.Count == 0
            ? ScopeNodePages.Empty(filter)
            : await hierarchy.GetChildrenAsync(parent.LevelKey, parent.Scope.ScopeId, filter, ids, cancellationToken);
        return new PaginatedData<ScopeItemDto>
        {
            Items = page.Items.Select(n => new ScopeItemDto(level.Key, n.ScopeId, n.Name, n.Key, n.Tags)).ToList(),
            PageNumber = page.PageNumber,
            PageSize = page.PageSize,
            TotalRecords = page.TotalRecords
        };
    }
}
