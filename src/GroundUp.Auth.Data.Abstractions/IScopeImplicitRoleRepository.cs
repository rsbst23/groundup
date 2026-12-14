using GroundUp.Auth.Core.Dtos;
using GroundUp.Core.Results;
using GroundUp.Core.Scopes;

namespace GroundUp.Auth.Data.Abstractions;

/// <summary>
/// The implicit roles of scopes (GU-116). SYSTEM BYPASS: every call names the scope explicitly; the
/// caller (<c>IScopeAccessService</c>) checks who may read or change it.
/// </summary>
public interface IScopeImplicitRoleRepository
{
    /// <summary>The scope's implicit role, or null when it has none.</summary>
    /// <param name="scope">The scope.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task<ScopeImplicitRoleDto?> GetAsync(ScopeRef scope, CancellationToken cancellationToken = default);

    /// <summary>
    /// Sets the scope's implicit role, replacing the one it had.
    /// </summary>
    /// <param name="row">The scope, its parent and the role.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The saved row; 409 <c>CONFLICT</c> when another change of the same scope was saved at the same time.</returns>
    Task<OperationResult<ScopeImplicitRoleDto>> SetAsync(ScopeImplicitRoleDto row, CancellationToken cancellationToken = default);

    /// <summary>
    /// The scopes of <paramref name="levelId"/> directly under <paramref name="parentScopeId"/> that have an
    /// implicit role (ids only, one query), for the children a member of the parent may open.
    /// </summary>
    /// <param name="parentScopeId">The parent scope.</param>
    /// <param name="levelId">The children's level.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task<IReadOnlyList<Guid>> GetScopeIdsUnderAsync(Guid parentScopeId, Guid levelId, CancellationToken cancellationToken = default);

    /// <summary>Removes the scope's implicit role; nothing happens when it has none.</summary>
    /// <param name="scope">The scope.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task ClearAsync(ScopeRef scope, CancellationToken cancellationToken = default);
}
