using GroundUp.Core.Results;
using GroundUp.Security.Core.Dtos;

namespace GroundUp.Security;

/// <summary>
/// Object-level grants (GU-40, Requirement 3 and 5). Every call checks its <c>security.grants.*</c> permission at the
/// scope of the item, not at the request's current scope, so the same service serves an API and an SDK caller.
/// </summary>
public interface IAccessGrantService
{
    /// <summary>The grants that count for an item, own and inherited (<c>security.grants.read</c>).</summary>
    Task<OperationResult<IReadOnlyList<AccessGrantDto>>> ListAsync(string itemType, Guid itemId, CancellationToken cancellationToken = default);

    /// <summary>Gives a role a policy on an item (<c>security.grants.create</c>); recomputed at once, or waiting when Deferred.</summary>
    Task<OperationResult<AccessGrantDto>> GrantAsync(GrantAccessRequest request, CancellationToken cancellationToken = default);

    /// <summary>Removes a grant (<c>security.grants.delete</c>); recomputed at once, or waiting when Deferred.</summary>
    Task<OperationResult> RevokeAsync(Guid grantId, CancellationToken cancellationToken = default);

    /// <summary>A scope's changes waiting to be applied (<c>security.grants.read</c>).</summary>
    Task<OperationResult<IReadOnlyList<PendingAccessChangeDto>>> PendingAsync(string levelKey, Guid scopeId, CancellationToken cancellationToken = default);

    /// <summary>Asks for a scope's waiting changes to be applied in the background (<c>security.grants.apply</c>); 202.</summary>
    Task<OperationResult> ApplyAsync(string levelKey, Guid scopeId, CancellationToken cancellationToken = default);
}
