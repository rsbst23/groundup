using GroundUp.Auth.Core.Dtos;
using GroundUp.Core.Models;
using GroundUp.Core.Results;
using GroundUp.Data.Abstractions;

namespace GroundUp.Auth.Data.Abstractions;

/// <summary>
/// Repository interface for Tenant entities. Provides standard CRUD operations
/// plus custom lookup methods by slug and hierarchical child tenant queries.
/// </summary>
public interface ITenantRepository : IBaseRepository<TenantDto>
{
    /// <summary>
    /// Retrieves a tenant by its URL-friendly slug identifier.
    /// </summary>
    /// <param name="slug">The tenant slug to search for.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The matching tenant DTO or a NotFound result.</returns>
    Task<OperationResult<TenantDto>> GetBySlugAsync(
        string slug,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Retrieves all child tenants of a given parent tenant with pagination and filtering.
    /// </summary>
    /// <param name="parentTenantId">The parent tenant identifier.</param>
    /// <param name="filterParams">Filtering, sorting, and pagination parameters.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A paginated result containing the child tenant DTOs.</returns>
    Task<OperationResult<PaginatedData<TenantDto>>> GetChildTenantsAsync(
        Guid parentTenantId,
        FilterParams filterParams,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Retrieves a tenant by its slug, bypassing the ambient tenant-context visibility filter.
    /// Soft-deleted tenants are still excluded.
    /// </summary>
    /// <remarks>
    /// <b>SECURITY:</b> This method bypasses tenant visibility enforcement. The intended
    /// consumer is <c>HostTenantResolver</c>, which runs before any tenant context is
    /// established and must resolve a tenant from the request Host header's subdomain.
    /// </remarks>
    /// <param name="slug">The tenant slug to search for.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The matching tenant DTO or a NotFound result.</returns>
    Task<OperationResult<TenantDto>> GetBySlugBypassFilterAsync(
        string slug,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Retrieves multiple tenants by their IDs in a single query, bypassing the
    /// ambient tenant-context visibility filter. Soft-deleted tenants are still excluded.
    /// </summary>
    /// <remarks>
    /// <b>SECURITY:</b> This method bypasses tenant visibility enforcement. Callers MUST
    /// validate that the requested tenant IDs are authorized for the current user before
    /// invoking this method. The only intended consumer is <c>AuthSessionService.SetTenantAsync</c>,
    /// which validates membership via <c>IUserTenantRepository.GetAllMembershipsForUserAsync</c>
    /// before calling this method with the user's own membership tenant IDs.
    /// </remarks>
    /// <param name="tenantIds">The tenant identifiers to fetch.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A list of tenant DTOs matching the given IDs (excluding soft-deleted), in no particular order.</returns>
    Task<OperationResult<List<TenantDto>>> GetByIdsBypassFilterAsync(
        IEnumerable<Guid> tenantIds,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// The organizations whose slug is one of <paramref name="slugs"/> (lower case), in one query,
    /// bypassing the tenant filter and excluding soft-deleted ones (GU-117: the startup check for
    /// reserved slugs).
    /// </summary>
    /// <param name="slugs">The slugs to look for, in lower case.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task<OperationResult<List<TenantDto>>> GetBySlugsBypassFilterAsync(
        IReadOnlyCollection<string> slugs,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// The tenant's default role id (GU-95), or null for none. System-level read: the caller names the
    /// tenant (the default-role grant runs before a tenant is selected).
    /// </summary>
    /// <param name="tenantId">The tenant.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The role id or null; NotFound when the tenant does not exist.</returns>
    Task<OperationResult<Guid?>> GetDefaultRoleIdAsync(
        Guid tenantId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Sets or clears the tenant's default role (GU-95). The caller has already checked that the role
    /// belongs to the tenant and may be the default.
    /// </summary>
    /// <param name="tenantId">The tenant.</param>
    /// <param name="roleId">The role, or null for none.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Success; NotFound when the tenant does not exist.</returns>
    Task<OperationResult> SetDefaultRoleIdAsync(
        Guid tenantId,
        Guid? roleId,
        CancellationToken cancellationToken = default);
}
