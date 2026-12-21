using GroundUp.Auth.Core.Dtos;
using GroundUp.Core.Results;

namespace GroundUp.Auth.Services.Enterprise;

/// <summary>
/// Enterprise organizations (GU-69): each gets its own identity provider realm, and its first admin is invited by
/// email. Every check is made here (SDK-first): who may create one depends on a setting
/// (<c>auth.enterprise.creation</c>), so there is no attribute to enforce.
/// </summary>
public interface IEnterpriseOrganizationService
{
    /// <summary>Whether the caller may create one now, and the address pattern for a form's preview.</summary>
    Task<OperationResult<EnterpriseCreationOptionsDto>> GetCreationOptionsAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Creates the organization, its realm and app client, and invites its first admin. 201 on success. Refusals:
    /// 401; 403 <c>SYSTEM_ADMIN_REQUIRED</c> or <c>EMAIL_NOT_VERIFIED</c>; 422 <c>ENTERPRISE_NOT_CONFIGURED</c>,
    /// <c>INVITATION_URL_NOT_CONFIGURED</c> or <c>ENTERPRISE_LIMIT_REACHED</c>; 400 with field errors; 409
    /// <c>SLUG_COLLISION</c>; 502 <c>IDP_ERROR</c>. A failure after the organization was written undoes every
    /// finished step, so nothing is left behind.
    /// </summary>
    Task<OperationResult<EnterpriseOrganizationDto>> CreateAsync(CreateEnterpriseOrganizationDto request, CancellationToken cancellationToken = default);

    /// <summary>
    /// The Active enterprise organizations the caller created, each with its latest first-admin invitation (no link), so
    /// a self-service creator can follow and resend it (GU-69 part 3). Any signed-in person; only their own.
    /// </summary>
    Task<OperationResult<List<CreatedEnterpriseOrganizationDto>>> ListCreatedByMeAsync(CancellationToken cancellationToken = default);

    /// <summary>The organization's latest first-admin invitation (System Admins, and its creator until a first admin joins).</summary>
    Task<OperationResult<InvitationDto>> GetFirstAdminInvitationAsync(Guid tenantId, CancellationToken cancellationToken = default);

    /// <summary>
    /// The organization's realm (System Admins and, until a first admin joins, its creator; GU-69 part 2): whether registration has closed, and its console's address.
    /// </summary>
    Task<OperationResult<EnterpriseRealmStatusDto>> GetRealmStatusAsync(Guid tenantId, CancellationToken cancellationToken = default);
    /// <summary>Sends the pending first-admin invitation again with a new link (System Admins, and its creator until a first admin joins).</summary>
    Task<OperationResult<SentInvitationDto>> ResendFirstAdminInvitationAsync(Guid tenantId, CancellationToken cancellationToken = default);

    /// <summary>Revokes the pending first-admin invitation; its pending membership and role go (System Admins, and its creator until a first admin joins).</summary>
    Task<OperationResult> RevokeFirstAdminInvitationAsync(Guid tenantId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Invites a new first admin after a revoke, while the organization has no active member (System Admins, and its creator until a first admin joins).
    /// </summary>
    Task<OperationResult<SentInvitationDto>> CreateFirstAdminInvitationAsync(Guid tenantId, string? email, CancellationToken cancellationToken = default);
}
