using GroundUp.Api.Controllers;
using GroundUp.Auth.Core.Dtos;
using GroundUp.Auth.Services.Enterprise;
using GroundUp.Core.Results;
using Microsoft.AspNetCore.Mvc;

namespace GroundUp.Auth.Api.Controllers;

/// <summary>
/// Enterprise organizations (GU-69): each gets its own identity provider realm, and its first admin is invited by
/// email. A thin HTTP adapter: who may do what (System Admins, or anyone with a verified email when
/// <c>auth.enterprise.creation</c> allows self-service) is decided by <see cref="IEnterpriseOrganizationService"/>.
/// </summary>
[Route("api/organizations/enterprise")]
public sealed class EnterpriseOrganizationsController : BaseController
{
    private readonly IEnterpriseOrganizationService _service;

    /// <summary>
    /// Initializes a new instance of <see cref="EnterpriseOrganizationsController"/>.
    /// </summary>
    public EnterpriseOrganizationsController(IEnterpriseOrganizationService service)
    {
        _service = service;
    }

    /// <summary>Whether the caller may create one now, and the address pattern for a form's preview.</summary>
    [HttpGet("creation")]
    public async Task<ActionResult<OperationResult<EnterpriseCreationOptionsDto>>> CreationOptions(CancellationToken cancellationToken = default)
        => ToActionResult(await _service.GetCreationOptionsAsync(cancellationToken));

    /// <summary>
    /// Creates an enterprise organization with its realm and app client, and emails its first admin an invitation.
    /// The response never contains the realm name; it carries the first admin's link once, for the creator to pass on.
    /// </summary>
    [HttpPost]
    public async Task<ActionResult<OperationResult<EnterpriseOrganizationDto>>> Create(
        [FromBody] CreateEnterpriseOrganizationDto request, CancellationToken cancellationToken = default)
        => ToActionResult(await _service.CreateAsync(request, cancellationToken));

    /// <summary>The enterprise organizations the caller created, each with its first-admin invitation (GU-69 part 3).</summary>
    [HttpGet("created-by-me")]
    public async Task<ActionResult<OperationResult<List<CreatedEnterpriseOrganizationDto>>>> CreatedByMe(CancellationToken cancellationToken = default)
        => ToActionResult(await _service.ListCreatedByMeAsync(cancellationToken));

    /// <summary>The organization's latest first-admin invitation (System Admins, and its creator until a first admin joins).</summary>
    [HttpGet("{tenantId:guid}/first-admin-invitation")]
    public async Task<ActionResult<OperationResult<InvitationDto>>> FirstAdminInvitation(
        Guid tenantId, CancellationToken cancellationToken = default)
        => ToActionResult(await _service.GetFirstAdminInvitationAsync(tenantId, cancellationToken));

    /// <summary>The organization's realm: whether registration has closed, and its console's address (System Admins, and its creator until a first admin joins).</summary>
    [HttpGet("{tenantId:guid}/realm-status")]
    public async Task<ActionResult<OperationResult<EnterpriseRealmStatusDto>>> RealmStatus(
        Guid tenantId, CancellationToken cancellationToken = default)
        => ToActionResult(await _service.GetRealmStatusAsync(tenantId, cancellationToken));

    /// <summary>Invites a new first admin after a revoke, while the organization has no admin (System Admins, and its creator until a first admin joins).</summary>
    [HttpPost("{tenantId:guid}/first-admin-invitation")]
    public async Task<ActionResult<OperationResult<SentInvitationDto>>> InviteFirstAdmin(
        Guid tenantId, [FromBody] FirstAdminInvitationRequestDto request, CancellationToken cancellationToken = default)
        => ToActionResult(await _service.CreateFirstAdminInvitationAsync(tenantId, request.Email, cancellationToken));

    /// <summary>Sends the pending first-admin invitation again with a new link; the old link stops working (System Admins, and its creator until a first admin joins).</summary>
    [HttpPost("{tenantId:guid}/first-admin-invitation/resend")]
    public async Task<ActionResult<OperationResult<SentInvitationDto>>> ResendFirstAdminInvitation(
        Guid tenantId, CancellationToken cancellationToken = default)
        => ToActionResult(await _service.ResendFirstAdminInvitationAsync(tenantId, cancellationToken));

    /// <summary>Revokes the pending first-admin invitation; its pending membership and role go (System Admins, and its creator until a first admin joins).</summary>
    [HttpPost("{tenantId:guid}/first-admin-invitation/revoke")]
    public async Task<ActionResult<OperationResult>> RevokeFirstAdminInvitation(
        Guid tenantId, CancellationToken cancellationToken = default)
        => ToActionResult(await _service.RevokeFirstAdminInvitationAsync(tenantId, cancellationToken));
}
