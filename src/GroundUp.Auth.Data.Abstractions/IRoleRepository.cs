using GroundUp.Auth.Core.Dtos;
using GroundUp.Core.Models;
using GroundUp.Core.Results;
using GroundUp.Core.Scopes;
using GroundUp.Data.Abstractions;

namespace GroundUp.Auth.Data.Abstractions;

/// <summary>
/// Repository interface for Role entities. Provides standard CRUD operations
/// plus methods for managing policy assignments via the RolePolicy junction.
/// </summary>
public interface IRoleRepository : IBaseRepository<RoleDto>
{
    /// <summary>
    /// A page of the current tenant's roles with <c>isDefault</c> and the counts (GU-97), by name unless
    /// sorted. Sort: <c>name</c>, <c>roleType</c>, <c>policyCount</c>, <c>activeMemberCount</c>,
    /// <c>pendingMemberCount</c>; filter: <c>roleType</c>,
    /// <c>isSystem</c>; search: name and description. Other fields are ignored.
    /// </summary>
    /// <param name="filterParams">Paging, sorting, filters and search.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The page; 403 <c>TENANT_REQUIRED</c> without a current tenant.</returns>
    Task<OperationResult<PaginatedData<TenantRoleDto>>> ListAsync(
        FilterParams filterParams,
        CancellationToken cancellationToken = default);

    /// <summary>The role's policy and member counts (in the current tenant).</summary>
    /// <param name="roleId">The role identifier.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The counts (zeros for an unknown role).</returns>
    Task<OperationResult<RoleCountsDto>> GetCountsAsync(Guid roleId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Retrieves all policies assigned to a given role.
    /// </summary>
    /// <param name="roleId">The role identifier.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A list of policy DTOs assigned to the role, or a NotFound result if the role does not exist.</returns>
    Task<OperationResult<List<PolicyDto>>> GetPoliciesForRoleAsync(
        Guid roleId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// The policies of a role owned on <paramref name="chain"/> (GU-105 task 8): at the chain's scope
    /// or above it.
    /// </summary>
    /// <param name="roleId">The role identifier.</param>
    /// <param name="chain">The current scope's chain.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The role's policies, or NotFound when the role is not owned on the chain.</returns>
    Task<OperationResult<List<PolicyDto>>> GetPoliciesForRoleAsync(
        Guid roleId,
        ScopeChain chain,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Assigns a policy to a role. Idempotent — returns success if already assigned.
    /// </summary>
    /// <param name="roleId">The role identifier.</param>
    /// <param name="policyId">The policy identifier to assign.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>
    /// 201 with the new link, 200 with the existing one, or NotFound if the role or policy does not
    /// exist in the current tenant.
    /// </returns>
    Task<OperationResult<RolePolicyDto>> AssignPolicyAsync(
        Guid roleId,
        Guid policyId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Assigns a policy to a role at the chain's scope (GU-105 Requirement 4.3). Idempotent.
    /// </summary>
    /// <param name="roleId">The role, owned at the chain's scope.</param>
    /// <param name="policyId">The policy, owned on <paramref name="chain"/> (at the scope or above).</param>
    /// <param name="chain">The current scope's chain.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>201 with the new link, 200 with the existing one, or NotFound for a role or policy not owned there.</returns>
    Task<OperationResult<RolePolicyDto>> AssignPolicyAsync(
        Guid roleId,
        Guid policyId,
        ScopeChain chain,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Removes a policy assignment from a role.
    /// </summary>
    /// <param name="roleId">The role identifier.</param>
    /// <param name="policyId">The policy identifier to remove.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The removed link, or NotFound if the assignment does not exist.</returns>
    Task<OperationResult<RolePolicyDto>> RemovePolicyAsync(
        Guid roleId,
        Guid policyId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Finds a role by ID in any tenant. System-level bypass: the role service needs System Admin,
    /// which lives in the System tenant, and checks the role's tenant itself.
    /// </summary>
    /// <param name="roleId">The role identifier.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The role, or NotFound.</returns>
    Task<OperationResult<RoleDto>> FindByIdAnyTenantAsync(
        Guid roleId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// As <see cref="FindByIdAnyTenantAsync(Guid, CancellationToken)"/>, for code that works in a
    /// known tenant without a current tenant (sign-in callbacks): a built-in level Admin, which is
    /// owned at System and shared by every tenant, reports <paramref name="tenantId"/> as its tenant
    /// (GU-105 bridge until task 6). Other roles report their own tenant, which the caller checks.
    /// </summary>
    /// <param name="roleId">The role identifier.</param>
    /// <param name="tenantId">The tenant the caller works in.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The role, or NotFound.</returns>
    Task<OperationResult<RoleDto>> FindByIdAnyTenantAsync(
        Guid roleId,
        Guid tenantId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// The roles visible at the chain's scope (GU-105): owned on the chain and assignable at the scope's
    /// level or below, with the owner and whether each is inherited, paged. Counts are at the scope.
    /// Sort: <c>name</c>, <c>roleType</c>, <c>policyCount</c>, <c>activeMemberCount</c>,
    /// <c>pendingMemberCount</c>; filter: <c>roleType</c>, <c>isSystem</c>, <c>ownerLevel</c> and
    /// <c>assignableLevel</c> (level keys); search: name and description. SYSTEM BYPASS: no current tenant.
    /// </summary>
    /// <param name="chain">The scope's chain (current scope first).</param>
    /// <param name="filterParams">Paging, sorting, filters and search.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task<OperationResult<PaginatedData<ScopedRoleDto>>> ListAtAsync(
        ScopeChain chain,
        FilterParams filterParams,
        CancellationToken cancellationToken = default);

    /// <summary>One role as <see cref="ListAtAsync"/> shows it, or NotFound when it is not visible at the scope.</summary>
    /// <param name="roleId">The role.</param>
    /// <param name="chain">The scope's chain (current scope first).</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task<OperationResult<ScopedRoleDto>> GetAtAsync(
        Guid roleId,
        ScopeChain chain,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// The id of the role owned at System with this name (case-insensitive), for the roles an application
    /// defines in code (GU-113). NotFound when there is none.
    /// </summary>
    /// <param name="name">The role name.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task<OperationResult<Guid>> FindSystemRoleIdAsync(string name, CancellationToken cancellationToken = default);

    /// <summary>
    /// Finds a role by name (case-insensitive) in <paramref name="tenantId"/>. System-level bypass:
    /// targets the tenant explicitly, for sign-in callbacks that run before a tenant is selected.
    /// </summary>
    /// <param name="tenantId">The tenant.</param>
    /// <param name="name">The role name.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The role, or NotFound.</returns>
    Task<OperationResult<RoleDto>> GetByNameAsync(
        Guid tenantId,
        string name,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Adds a role owned at the current scope and assignable at <paramref name="assignableLevelId"/>
    /// (GU-105: the scope's level or one below it; the role service checks which). As
    /// <c>AddAsync</c> otherwise: 409 <c>CONFLICT</c> for a taken name.
    /// </summary>
    /// <param name="role">The role (name, description, type).</param>
    /// <param name="assignableLevelId">The level it is assigned at.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task<OperationResult<RoleDto>> AddAssignableAtAsync(RoleDto role, Guid assignableLevelId, CancellationToken cancellationToken = default);

    /// <summary>
    /// The built-in Admin role of a level (GU-105 design §4.2): built in and assignable at
    /// <paramref name="levelId"/>. SYSTEM BYPASS: one role, owned at System, for every scope of the level.
    /// </summary>
    /// <param name="levelId">The level.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The role (its <c>TenantId</c> is the owner scope), or NotFound before the seeders ran.</returns>
    Task<OperationResult<RoleDto>> GetLevelAdminAsync(Guid levelId, CancellationToken cancellationToken = default);

    /// <summary>
    /// What uses a role of the current tenant (GU-95): its holders at every scope (GU-105 G8), pending
    /// invitations, active join links, and whether it is any tenant's default role. Checked before a delete.
    /// </summary>
    /// <param name="roleId">The role.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The usage, or NotFound for a role that is not in the current tenant.</returns>
    Task<OperationResult<RoleUsageDto>> GetUsageAsync(
        Guid roleId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// The permissions a role grants, one row per permission and policy, ordered by key (GU-96).
    /// System-level read by role id: role grants are also checked in sign-in callbacks, before a
    /// tenant is selected, so the caller checks the role's tenant itself.
    /// </summary>
    /// <param name="roleId">The role.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The grants (empty for a role without policies or an unknown id).</returns>
    Task<OperationResult<List<RoleGrantDto>>> GetPermissionGrantsAsync(
        Guid roleId,
        CancellationToken cancellationToken = default);
}
