using GroundUp.Auth.Core;
using GroundUp.Auth.Core.Dtos;
using GroundUp.Auth.Core.Enums;
using GroundUp.Auth.Data.Abstractions;
using GroundUp.Auth.Services.Events;
using GroundUp.Auth.Services.Membership;
using GroundUp.Auth.Services.Roles;
using GroundUp.Core.Results;
using GroundUp.Data.Abstractions;
using Microsoft.Extensions.Logging;

namespace GroundUp.Auth.Services.Invitations;

/// <summary>What accepting an invitation came to: the invitee was already a member, or a refusal to return.</summary>
/// <param name="AlreadyMember">True when the invitee was an Active member already: the invitation is closed, roles unchanged.</param>
/// <param name="Refusal">Set when the invitation was not accepted; nothing changed.</param>
internal readonly record struct InvitationAcceptance(bool AlreadyMember, FlowResult? Refusal);

/// <summary>
/// Accepts an invitation for a user already resolved (GU-68 Requirement 7.4-7.6): an Active member only closes it; else
/// the creator must still be allowed to grant the role (not for a first admin, GU-69), then the invitation is accepted
/// and the membership activated together, and the accepted event published. Used by the invitation callback and,
/// for a pending invitation found at sign-in on an enterprise organization's host, by enterprise sign-in (GU-69 part 2).
/// </summary>
internal sealed class InvitationAcceptor
{
    private readonly IInvitationRepository _invitations;
    private readonly IUserTenantRepository _memberships;
    private readonly RoleGrantPolicy _rolePolicy;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ScopeAccessRevoker _accessRevoker;
    private readonly ILogger<InvitationAcceptor> _logger;

    public InvitationAcceptor(
        IInvitationRepository invitations,
        IUserTenantRepository memberships,
        RoleGrantPolicy rolePolicy,
        IUnitOfWork unitOfWork,
        ScopeAccessRevoker accessRevoker,
        ILogger<InvitationAcceptor> logger)
    {
        _invitations = invitations;
        _memberships = memberships;
        _rolePolicy = rolePolicy;
        _unitOfWork = unitOfWork;
        _accessRevoker = accessRevoker;
        _logger = logger;
    }

    /// <summary>
    /// Accepts <paramref name="invitation"/> for <paramref name="userId"/>. The caller has checked the invitation is
    /// pending and that the user is the invitee. <paramref name="beforeChanges"/> runs after the checks and before
    /// anything is written (the session lifetime check); a result from it is returned as the refusal.
    /// </summary>
    public async Task<InvitationAcceptance> AcceptAsync(
        InvitationDto invitation, Guid userId, Func<Task<FlowResult?>>? beforeChanges = null, CancellationToken cancellationToken = default)
    {
        var tenantId = invitation.TenantId;

        // Already an active member: close the invitation, change no roles
        var membership = await GetMembershipAsync(userId, tenantId);
        if (membership is { Status: MembershipStatus.Active })
        {
            await _invitations.TryAcceptAsync(invitation.Id, userId);
            await PublishAcceptedAsync(invitation, userId, alreadyMember: true);
            return new InvitationAcceptance(true, null);
        }

        // The creator must still be allowed to grant the role. Not for a first admin (GU-69): its creator, a System
        // Admin or a self-service creator, is not a member of the organization, and the organization made the grant itself
        var role = await _rolePolicy.FindAssignableInTenantAsync(invitation.RoleId, tenantId);
        var grantCheck = invitation.Kind == InvitationKind.FirstAdmin
            ? OperationResult.Ok()
            : role.Success && role.Data is not null
                ? await _rolePolicy.CheckAsync(invitation.CreatedByUserId, userId, role.Data, RoleChange.Assign, RoleAssignmentSource.Invitation)
                : OperationResult.NotFound();
        if (!grantCheck.Success)
        {
            _logger.LogInformation(
                "Invitation {InvitationId} refused: its creator may no longer grant role {RoleId}", invitation.Id, invitation.RoleId);
            return Refused(AuthErrorCodes.InvitationNoLongerValid, "This invitation is no longer valid. Ask the organization to send a new one.", 403);
        }

        if (beforeChanges is not null && await beforeChanges() is { } stop)
        {
            return new InvitationAcceptance(false, stop);
        }

        if (membership is null)
        {
            return Refused(AuthErrorCodes.InvitationNoLongerValid, "This invitation is no longer valid.", 410);
        }

        // Accept and activate, together
        OperationResult transaction;
        try
        {
            transaction = await _unitOfWork.ExecuteInTransactionAsync(async ct =>
            {
                // Of two concurrent acceptances only one gets past this (Requirement 7.4)
                if (!await _invitations.TryAcceptAsync(invitation.Id, userId, ct))
                {
                    throw new InvitationAlreadyUsedException();
                }

                var activated = await _memberships.ReactivateMembershipAsync(userId, tenantId, ct);
                if (!activated.Success)
                {
                    throw new InvalidOperationException($"Activating the membership failed: {activated.Message}");
                }
            }, cancellationToken);
        }
        catch (InvitationAlreadyUsedException)
        {
            return Refused(AuthErrorCodes.InvitationAlreadyUsed, "This invitation has already been used.", 410);
        }

        if (!transaction.Success)
        {
            return Refused("INVITATION_ACCEPT_FAILED", "The invitation could not be accepted. Please try again.", 500);
        }

        // After commit: the roles now count
        _accessRevoker.EvictPermissions(userId, tenantId);
        await PublishAcceptedAsync(invitation, userId, alreadyMember: false);
        _logger.LogInformation("Invitation {InvitationId} accepted by user {UserId}", invitation.Id, userId);
        return new InvitationAcceptance(false, null);
    }

    private static InvitationAcceptance Refused(string code, string message, int status)
        => new(false, FlowResult.Error(code, message, status));

    private Task PublishAcceptedAsync(InvitationDto invitation, Guid userId, bool alreadyMember)
        => _accessRevoker.PublishSafelyAsync(
            new InvitationAccepted
            {
                InvitationId = invitation.Id,
                AlreadyMember = alreadyMember,
                Kind = invitation.Kind,
                TenantId = invitation.TenantId,
                UserId = userId
            },
            CancellationToken.None);

    private async Task<UserTenantDto?> GetMembershipAsync(Guid userId, Guid tenantId)
    {
        var memberships = await _memberships.GetAllMembershipsForUserAsync(userId);
        return memberships.Success ? memberships.Data?.FirstOrDefault(m => m.TenantId == tenantId) : null;
    }

    private sealed class InvitationAlreadyUsedException : Exception;
}
