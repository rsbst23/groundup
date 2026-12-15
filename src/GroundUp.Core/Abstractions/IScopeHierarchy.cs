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
    /// <summary>The key of the level this hierarchy serves (for example "team").</summary>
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
    /// scopes under that parent. With <paramref name="onlyScopeIds">, only those children (the ones a
    /// user may open, GU-116), still paged, searched and counted in the hierarchy's own store.
    /// </summary>
    /// <param name="parentLevelKey">The parent's level key.</param>
    /// <param name="parentScopeId">The parent's id.</param>
    /// <param name="filter">Paging and search.</param>
    /// <param name="onlyScopeIds">When given, the children to keep; null for every child.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task<PaginatedData<ScopeNodeInfo>> GetChildrenAsync(
        string parentLevelKey,
        Guid parentScopeId,
        FilterParams filter,
        IReadOnlyCollection<Guid>? onlyScopeIds = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// This level's scopes whose name contains <paramref name="term"/> (case-insensitive), ordered by
    /// name, at most <paramref name="limit"/> (GU-105 task 13: the scope picker's search). Callers filter
    /// the matches by what the user may enter.
    /// </summary>
    /// <param name="term">The text to find in the name; not empty.</param>
    /// <param name="limit">The most matches to return.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task<IReadOnlyList<ScopeNodeInfo>> SearchAsync(string term, int limit, CancellationToken cancellationToken = default);

    /// <summary>
    /// The child of the given parent whose key is <paramref name="key"/>, ignoring case, in one read;
    /// null when there is none (GU-117: addresses such as <c>/acme/projects/WEB</c>). A level without
    /// keys keeps this default and returns null. A level whose keys are unique across all parents (the
    /// Tenant level's slugs) may ignore the parent.
    /// </summary>
    /// <param name="parentLevelKey">The parent's level key.</param>
    /// <param name="parentScopeId">The parent's id.</param>
    /// <param name="key">The key to find; compared without regard to case.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task<ScopeNodeInfo?> FindByKeyAsync(string parentLevelKey, Guid parentScopeId, string key, CancellationToken cancellationToken = default)
        => Task.FromResult<ScopeNodeInfo?>(null);
}
