using GroundUp.Auth.Core.Dtos;
using GroundUp.Core.Dtos.Scopes;
using GroundUp.Core.Models;
using GroundUp.Core.Results;

namespace GroundUp.Auth.Services.Scopes;

/// <summary>
/// The scope levels and the scopes under a scope, for pickers and admin screens (GU-105 design §8.1:
/// <c>GET /api/scopes/levels</c> and <c>GET /api/scopes/{levelKey}/{scopeId}/children</c>). Checked in
/// code for a signed-in user; what a caller sees under a scope is limited to their reach.
/// </summary>
public interface IScopeDirectoryService
{
    /// <summary>The registered levels: keys, names, parents, inherit and nesting flags, in display order.</summary>
    /// <returns>The levels; 401 without a signed-in user.</returns>
    Task<OperationResult<IReadOnlyList<ScopeLevelDto>>> ListLevelsAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// A page of the scopes of one level directly under a parent scope. Every child for someone who may
    /// manage below the parent (a System Admin, an Admin at or above it, <c>auth.scopes.manage-below</c>);
    /// otherwise the children the caller may open: an Active membership, or the child's implicit role
    /// for a member of the parent (GU-116). <paramref name="childLevelKey"/> may be left out when only
    /// one level sits under the parent's level.
    /// </summary>
    /// <param name="parentLevelKey">The parent's level, for example <c>tenant</c>.</param>
    /// <param name="parentScopeId">The parent scope.</param>
    /// <param name="childLevelKey">The children's level: a level under the parent's, or the parent's own when it nests.</param>
    /// <param name="filter">Paging and search by name.</param>
    /// <param name="onlyScopeIds">When given, keep only these children (the settings tree's overrides); null for all.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The page; 400 for a level that is not under the parent's (or when it must be named); 401; 404 for an unknown level or parent.</returns>
    Task<OperationResult<PaginatedData<ScopeItemDto>>> ListChildrenAsync(
        string parentLevelKey,
        Guid parentScopeId,
        string? childLevelKey,
        FilterParams filter,
        IReadOnlyCollection<Guid>? onlyScopeIds = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// The scope picker's tree as far as it is known without loading branches (task 13): every scope the
    /// caller is an Active member of and the current scope, each with the scopes above it. A System
    /// Admin gets the System scope and the current scope's chain. Scopes shown only because they lead to
    /// one the caller may enter have <see cref="ScopeTreeNodeDto.CanEnter"/> false. Ordered from System
    /// down, then by name.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The nodes; 401 without a signed-in user.</returns>
    Task<OperationResult<IReadOnlyList<ScopeTreeNodeDto>>> GetTreeAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Scopes at any level whose name contains <paramref name="term"/> and that the caller may enter, at
    /// most 20, each with the scopes above it (so the picker can show the branches leading to them).
    /// Same node shape and order as <see cref="GetTreeAsync"/>.
    /// </summary>
    /// <param name="term">At least 2 characters.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The nodes; 400 for a shorter term; 401 without a signed-in user.</returns>
    Task<OperationResult<IReadOnlyList<ScopeTreeNodeDto>>> SearchAsync(string? term, CancellationToken cancellationToken = default);

    /// <summary>
    /// The scope an address names (GU-117 design §3): an organization by its slug, or the request
    /// host's organization when <paramref name="tenantSlug"/> is left out; with <paramref name="levelKey"/>
    /// and <paramref name="key"/>, the child at that level with that key; <c>level=system</c> alone is
    /// System. A scope that does not exist and one the caller may not enter are the same 404, so an
    /// address does not reveal a private scope. On an organization's host, only that organization and
    /// the ones under it resolve.
    /// </summary>
    /// <param name="tenantSlug">The organization's slug; null to use the host's organization.</param>
    /// <param name="levelKey">A level directly under Tenant, or <c>system</c>; null for the organization itself.</param>
    /// <param name="key">The scope's key at that level; given with <paramref name="levelKey"/> (not for System).</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>
    /// The scope and its chain; 400 <c>TENANT_REQUIRED</c>, <c>LEVEL_NOT_UNDER_TENANT</c> or for a
    /// level without a key; 401 without a signed-in user; 404 when not found or not allowed.
    /// </returns>
    Task<OperationResult<ResolvedScopeDto>> ResolveAsync(
        string? tenantSlug, string? levelKey, string? key, CancellationToken cancellationToken = default);
}
