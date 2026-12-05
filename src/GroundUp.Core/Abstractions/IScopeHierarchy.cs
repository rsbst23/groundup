using GroundUp.Core.Models;
using GroundUp.Core.Scopes;

namespace GroundUp.Core.Abstractions;

/// <summary>
/// Knows the scopes of one level: whether a scope exists, its name and parent, and its children.
/// GroundUp ships System and Tenant; an application registers one for each level it adds
/// (<c>services.AddScopeHierarchy&lt;T&gt;()</c>). Scoped: implementations usually read a DbContext.
/// <para>
/// Hierarchies answer structure only. They do not check who may see a scope; callers do.
/// </para>
/// </summary>
public interface IScopeHierarchy
{
    /// <summary>The key of the level this hierarchy serves (for example "workspace").</summary>
    string LevelKey { get; }

    /// <summary>
    /// The scope and its ancestors at this same level, most specific first, in one read. For a level
    /// that does not nest this is the scope alone; for Tenant it is the tenant and its parent tenants.
    /// The last entry's parent is at another level (or it is System). Empty when the scope does not exist.
    /// </summary>
    /// <param name="scopeId">The scope at this level.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task<IReadOnlyList<ScopeNodeInfo>> GetAncestorsAsync(Guid scopeId, CancellationToken cancellationToken = default);

    /// <summary>
    /// The scopes with these ids that exist, in one read (order not defined).
    /// </summary>
    /// <param name="scopeIds">Scope ids at this level.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task<IReadOnlyList<ScopeNodeInfo>> GetNodesAsync(IReadOnlyCollection<Guid> scopeIds, CancellationToken cancellationToken = default);

    /// <summary>
    /// A page of this level's scopes whose parent is the given scope, ordered by name;
    /// <see cref="FilterParams.SearchTerm"/> matches the name. An empty page when this level has no
    /// scopes under that parent.
    /// </summary>
    /// <param name="parentLevelKey">The parent's level key.</param>
    /// <param name="parentScopeId">The parent's id.</param>
    /// <param name="filter">Paging and search.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task<PaginatedData<ScopeNodeInfo>> GetChildrenAsync(
        string parentLevelKey, Guid parentScopeId, FilterParams filter, CancellationToken cancellationToken = default);
}
