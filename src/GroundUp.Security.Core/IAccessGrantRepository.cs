using GroundUp.Core.Results;
using GroundUp.Security.Core.Dtos;
using GroundUp.Security.Core.Entities;

namespace GroundUp.Security.Core;

/// <summary>The grants and the waiting changes of the current tenant, in the context that holds the secured records (GU-40).</summary>
public interface IAccessGrantRepository
{
    /// <summary>The scope of an item (a container, or a record with record grants) of the current tenant; not found otherwise.</summary>
    Task<OperationResult<Guid>> FindItemScopeAsync(string itemType, Guid itemId, CancellationToken cancellationToken = default);

    /// <summary>The grants that count for the item: its own and those inherited from the containers above it.</summary>
    Task<OperationResult<IReadOnlyList<AccessGrantDto>>> ListForItemAsync(string itemType, Guid itemId, CancellationToken cancellationToken = default);

    /// <summary>One grant of the current tenant, or not found.</summary>
    Task<OperationResult<AccessGrantDto>> GetAsync(Guid grantId, CancellationToken cancellationToken = default);

    /// <summary>Adds a grant for the current tenant; 409 when the role already has the policy on the item.</summary>
    Task<OperationResult<AccessGrantDto>> AddAsync(AccessGrant grant, CancellationToken cancellationToken = default);

    /// <summary>Removes a grant of the current tenant, or not found.</summary>
    Task<OperationResult> RemoveAsync(Guid grantId, CancellationToken cancellationToken = default);

    /// <summary>Records a waiting change of the item (Deferred).</summary>
    Task<OperationResult> AddPendingAsync(Guid scopeId, string itemType, Guid rootItemId, CancellationToken cancellationToken = default);

    /// <summary>The scope's changes not applied yet, oldest first.</summary>
    Task<OperationResult<IReadOnlyList<PendingAccessChangeDto>>> ListPendingAsync(Guid scopeId, CancellationToken cancellationToken = default);

    /// <summary>Marks the scope's pending changes Applying and returns them; changes already applying are left to their run.</summary>
    Task<OperationResult<IReadOnlyList<PendingAccessChangeDto>>> TakePendingAsync(Guid scopeId, CancellationToken cancellationToken = default);

    /// <summary>Marks changes applied.</summary>
    Task<OperationResult> MarkAppliedAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken = default);
}
