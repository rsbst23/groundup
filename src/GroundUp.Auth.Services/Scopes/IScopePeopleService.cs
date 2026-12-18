using GroundUp.Auth.Core.Dtos;
using GroundUp.Core.Models;
using GroundUp.Core.Results;
using GroundUp.Core.Scopes;

namespace GroundUp.Auth.Services.Scopes;

/// <summary>
/// The people of a scope (GU-92): its Active explicit members, as id and name, for anyone who may open the
/// scope, such as an application's "assign to" picker. Never email addresses, and never the people who only
/// hold the scope's implicit role (they are not listed as members either). Works the same from a controller
/// or called directly.
/// </summary>
public interface IScopePeopleService
{
    /// <summary>A page of the scope's people, by name; <see cref="FilterParams.SearchTerm"/> matches the name.</summary>
    /// <param name="scope">The scope.</param>
    /// <param name="filter">Paging and the search term.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The page; 401 without a signed-in user; 404 <c>SCOPE_NOT_FOUND</c> for a scope that does not exist or that the caller may not enter.</returns>
    Task<OperationResult<PaginatedData<ScopePersonDto>>> ListAsync(ScopeRef scope, FilterParams filter, CancellationToken cancellationToken = default);

    /// <summary>The same list for a scope named by its level key (for the HTTP API, <c>GET /api/scopes/{levelKey}/{scopeId}/people</c>).</summary>
    /// <param name="levelKey">The scope's level.</param>
    /// <param name="scopeId">The scope.</param>
    /// <param name="filter">Paging and the search term.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>As <see cref="ListAsync(ScopeRef, FilterParams, CancellationToken)"/>; 404 for an unknown level too.</returns>
    Task<OperationResult<PaginatedData<ScopePersonDto>>> ListAsync(string levelKey, Guid scopeId, FilterParams filter, CancellationToken cancellationToken = default);

    /// <summary>The person when <paramref name="userId"/> is an Active explicit member of the scope, else null.</summary>
    /// <param name="scope">The scope.</param>
    /// <param name="userId">The user to look for.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The person or null; 401 and 404 as for <see cref="ListAsync"/>.</returns>
    Task<OperationResult<ScopePersonDto?>> FindAsync(ScopeRef scope, Guid userId, CancellationToken cancellationToken = default);
}
