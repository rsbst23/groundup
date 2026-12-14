using GroundUp.Auth.Core.Dtos;
using GroundUp.Core.Results;

namespace GroundUp.Auth.Data.Abstractions;

/// <summary>
/// Removes the access data of a scope that is being deleted (GU-105 design §7). SYSTEM BYPASS: names
/// the scope explicitly. Call inside a unit-of-work transaction, before the scope's own row goes.
/// </summary>
public interface IScopeCleanupRepository
{
    /// <summary>
    /// Deletes the memberships at the scope and every membership below them, with their role
    /// assignments, the implicit roles of the scope and of its children (GU-116), then the roles and
    /// policies the scope owns. Refused, with nothing deleted, while a role it owns is assigned at another
    /// scope, offered by an invitation, a join link or another tenant's default role, or is the implicit
    /// role of another scope, or a policy it owns is attached to a role owned elsewhere.
    /// </summary>
    /// <param name="scopeId">The scope.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>What was removed; 409 <c>CONFLICT</c> listing what still uses the scope's roles or policies.</returns>
    Task<OperationResult<ScopeCleanupDto>> DeleteScopeAccessAsync(Guid scopeId, CancellationToken cancellationToken = default);
}
