using GroundUp.Auth.Core.Dtos;
using GroundUp.Auth.Core.Enums;
using GroundUp.Core.Models;
using GroundUp.Core.Results;
using GroundUp.Core.Scopes;
using GroundUp.Data.Abstractions;

namespace GroundUp.Auth.Data.Abstractions;

/// <summary>
/// Repository interface for Policy entities. Provides standard CRUD operations
/// plus methods for managing permission assignments via the PolicyPermission junction.
/// </summary>
public interface IPolicyRepository : IBaseRepository<PolicyDto>
{
    /// <summary>
    /// Retrieves all permissions assigned to a given policy.
    /// </summary>
    /// <param name="policyId">The policy identifier.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A list of permission DTOs assigned to the policy, or a NotFound result if the policy does not exist.</returns>
    Task<OperationResult<List<PermissionDto>>> GetPermissionsForPolicyAsync(
        Guid policyId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Assigns a permission to a policy. Idempotent — returns success if already assigned.
    /// </summary>
    /// <param name="policyId">The policy identifier.</param>
    /// <param name="permissionId">The permission identifier to assign.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A success result, or NotFound if the policy or permission does not exist.</returns>
    Task<OperationResult> AssignPermissionAsync(
        Guid policyId,
        Guid permissionId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Removes a permission assignment from a policy.
    /// </summary>
    /// <param name="policyId">The policy identifier.</param>
    /// <param name="permissionId">The permission identifier to remove.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A success result, or NotFound if the assignment does not exist.</returns>
    Task<OperationResult> RemovePermissionAsync(
        Guid policyId,
        Guid permissionId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// The current tenant's policies ordered by name, each with its permission keys and the number of
    /// the tenant's roles using it (GU-96).
    /// </summary>
    /// <param name="filterParams">Paging, and the fields <c>name</c>, <c>roleCount</c>, <c>permissionCount</c> (sort); search on name and description. Other fields are ignored.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A page of policies; 403 <c>TENANT_REQUIRED</c> without a current tenant.</returns>
    Task<OperationResult<PaginatedData<TenantPolicyDto>>> ListAsync(
        FilterParams filterParams,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// A policy owned at the current scope with its permissions and the scope's roles that use it (GU-96).
    /// </summary>
    /// <param name="policyId">The policy.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The policy, or NotFound for a policy that is not owned at the current scope.</returns>
    Task<OperationResult<PolicyDetailDto>> GetDetailAsync(
        Guid policyId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// A policy visible at the chain's scope (owned at a scope of the chain, GU-105) with its
    /// permissions and the roles owned on the chain that use it. SYSTEM BYPASS: the chain is explicit.
    /// </summary>
    /// <param name="policyId">The policy.</param>
    /// <param name="chain">The scope's chain (current scope first).</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The policy, or NotFound for a policy owned off the chain.</returns>
    Task<OperationResult<PolicyDetailDto>> GetDetailAsync(
        Guid policyId,
        ScopeChain chain,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// True when a role assigned below the System level uses the policy (GU-105 design §5.6: such a
    /// policy must not gain System-only permissions). SYSTEM BYPASS: every role, at every scope.
    /// </summary>
    /// <param name="policyId">The policy.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task<bool> IsUsedBelowSystemAsync(Guid policyId, CancellationToken cancellationToken = default);

    /// <summary>
    /// The policies owned at <paramref name="ownerScopeIds"/> that allow and that deny <paramref name="permissionKey"/>
    /// (GU-40: what an object-level grant's policy is matched against). SYSTEM BYPASS: the scopes are explicit.
    /// </summary>
    /// <param name="permissionKey">The permission key.</param>
    /// <param name="ownerScopeIds">The scopes whose policies count (a scope's chain).</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task<OperationResult<PermissionPolicyIdsDto>> GetPolicyIdsForPermissionAsync(
        string permissionKey,
        IReadOnlyCollection<Guid> ownerScopeIds,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Makes the policy hold exactly <paramref name="permissions"/> with their effects: removes the
    /// other links, adds the missing ones and updates the effect of links whose effect differs, in
    /// one save (GU-96, GU-103).
    /// </summary>
    /// <param name="policyId">A policy of the current tenant.</param>
    /// <param name="permissions">The permissions the policy holds afterwards (existing permission ids) and each one's effect.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>
    /// The links added, removed and changed; NotFound for a policy that is not in the current tenant;
    /// 409 <c>CONFLICT</c> when a concurrent change added the same link.
    /// </returns>
    Task<OperationResult<PolicyPermissionChangesDto>> ReplacePermissionsAsync(
        Guid policyId,
        IReadOnlyDictionary<Guid, PermissionEffect> permissions,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// The policies visible at the chain's scope (GU-105): owned on the chain, with the owner and
    /// whether each is inherited, paged. <c>roleCount</c> counts roles visible at the scope. Sort:
    /// <c>name</c>, <c>roleCount</c>, <c>permissionCount</c>, <c>deniedCount</c>; filter:
    /// <c>ownerLevel</c> (a level key); search: name and description. SYSTEM BYPASS: no current tenant.
    /// </summary>
    /// <param name="chain">The scope's chain (current scope first).</param>
    /// <param name="filterParams">Paging, sorting, filters and search.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task<OperationResult<PaginatedData<ScopedPolicyDto>>> ListAtAsync(
        ScopeChain chain,
        FilterParams filterParams,
        CancellationToken cancellationToken = default);

    /// <summary>One policy as <see cref="ListAtAsync"/> shows it, or NotFound when it is not visible at the scope.</summary>
    /// <param name="policyId">The policy.</param>
    /// <param name="chain">The scope's chain (current scope first).</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task<OperationResult<ScopedPolicyDto>> GetAtAsync(
        Guid policyId,
        ScopeChain chain,
        CancellationToken cancellationToken = default);
}
