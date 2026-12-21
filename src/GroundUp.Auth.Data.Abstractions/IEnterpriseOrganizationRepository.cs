using GroundUp.Auth.Core.Dtos;
using GroundUp.Core.Results;

namespace GroundUp.Auth.Data.Abstractions;

/// <summary>
/// The data steps of creating an enterprise organization (GU-69): the lock that makes the counts exact, the
/// Provisioning tenant, activating it, and removing everything a creation that did not finish wrote.
/// </summary>
public interface IEnterpriseOrganizationRepository
{
    /// <summary>
    /// Inside the caller's transaction, waits until no other creation holds the lock (a no-op write on the System
    /// tenant row), so the counts that follow cannot be passed by a concurrent creation.
    /// </summary>
    Task LockCreationAsync(CancellationToken cancellationToken = default);

    /// <summary>Enterprise organizations that exist, in any state (Provisioning included), not deleted.</summary>
    Task<int> CountAsync(CancellationToken cancellationToken = default);

    /// <summary>Enterprise organizations <paramref name="createdBy"/> (a user id, as the audit fields store it) created, in any state.</summary>
    Task<int> CountCreatedByAsync(string createdBy, CancellationToken cancellationToken = default);

    /// <summary>Whether <paramref name="createdBy"/> (a user id, as the audit fields store it) created the enterprise tenant.</summary>
    Task<bool> IsCreatedByAsync(Guid tenantId, string createdBy, CancellationToken cancellationToken = default);

    /// <summary>The Active enterprise tenants <paramref name="createdBy"/> created (GU-69 part 3), by name.</summary>
    Task<IReadOnlyList<TenantDto>> ListCreatedByAsync(string createdBy, CancellationToken cancellationToken = default);

    /// <summary>Whether any first-admin invitation of the tenant was accepted: a first admin has joined.</summary>
    Task<bool> HasAcceptedFirstAdminAsync(Guid tenantId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Adds an enterprise tenant in Provisioning: inactive, <c>ProvisioningStartedAt</c> set, and its realm name taken
    /// from its new id. 409 when the slug is taken.
    /// </summary>
    Task<OperationResult<TenantDto>> AddProvisioningAsync(string name, string slug, DateTime startedAt, CancellationToken cancellationToken = default);

    /// <summary>Makes a Provisioning tenant Active. 409 when it is not in Provisioning.</summary>
    Task<OperationResult> ActivateAsync(Guid tenantId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Removes a tenant still in Provisioning and every row its creation wrote: its invitations, role assignments,
    /// memberships, the pending users of its realm, and the tenant itself (hard deletes, so its slug is free again).
    /// Nothing to remove counts as done; an Active tenant is refused (409). Call it inside a transaction.
    /// </summary>
    Task<OperationResult> RemoveProvisioningAsync(Guid tenantId, CancellationToken cancellationToken = default);

    /// <summary>An enterprise tenant by id, in any state; NotFound for others.</summary>
    Task<OperationResult<TenantDto>> GetAsync(Guid tenantId, CancellationToken cancellationToken = default);

    /// <summary>The tenant's latest first-admin invitation, or NotFound.</summary>
    Task<OperationResult<InvitationDto>> GetFirstAdminInvitationAsync(Guid tenantId, CancellationToken cancellationToken = default);

    /// <summary>Whether the tenant has an Active member (an admin, once the first admin accepted).</summary>
    Task<bool> HasActiveMemberAsync(Guid tenantId, CancellationToken cancellationToken = default);

    /// <summary>Tenants still in Provisioning that started before <paramref name="startedBefore"/> (the sweep, design §9).</summary>
    Task<IReadOnlyList<TenantDto>> ListStaleProvisioningAsync(DateTime startedBefore, CancellationToken cancellationToken = default);

    /// <summary>Active enterprise tenants, for keeping their realms in step with the settings (design §9a).</summary>
    Task<IReadOnlyList<TenantDto>> ListActiveAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Active enterprise tenants whose first admin has accepted and whose realm is not yet known to have closed
    /// registration (<c>RegistrationClosedAt</c> null): the sweep closes it (GU-69 part 2, design §7).
    /// </summary>
    Task<IReadOnlyList<TenantDto>> ListRegistrationToCloseAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// The <c>sub</c>s of the tenant's TenantAdmins in its realm (GU-69 part 2, design §8): users of that realm, active,
    /// signed in at least once, with an Active membership and the built-in Admin role at the tenant.
    /// </summary>
    Task<IReadOnlyList<string>> ListTenantAdminIdentitiesAsync(Guid tenantId, string realmName, CancellationToken cancellationToken = default);

    /// <summary>Sets an enterprise tenant's join policy and identity provider alias (GU-69 part 2). NotFound for others.</summary>
    Task<OperationResult> UpdateSignInAsync(Guid tenantId, GroundUp.Auth.Core.Enums.JoinPolicy joinPolicy, string? identityProviderAlias, CancellationToken cancellationToken = default);

    /// <summary>Records that the tenant's realm closed registration; an earlier time already recorded stays.</summary>
    Task MarkRegistrationClosedAsync(Guid tenantId, DateTime closedAt, CancellationToken cancellationToken = default);

    /// <summary>
    /// The realm names of every enterprise organization that is Active or Provisioning, not deleted (GU-143): the realms
    /// whose app client carries the API's keys.
    /// </summary>
    Task<IReadOnlyList<string>> ListRealmNamesAsync(CancellationToken cancellationToken = default);
}
