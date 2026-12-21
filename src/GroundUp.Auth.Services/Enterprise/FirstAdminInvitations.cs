using GroundUp.Auth.Core.Dtos;
using GroundUp.Auth.Core.Enums;
using GroundUp.Auth.Data.Abstractions;
using GroundUp.Auth.Services.Invitations;
using GroundUp.Auth.Services.Roles;
using GroundUp.Auth.Services.Token;
using GroundUp.Core.Abstractions;
using GroundUp.Core.Results;
using GroundUp.Core.Scopes;
using Microsoft.Extensions.Logging;

namespace GroundUp.Auth.Services.Enterprise;

/// <summary>
/// The first admin's invitation of an enterprise organization (GU-69, design §8): a new pending user of the
/// organization's realm, never an existing one (one GroundUp user per realm account), a pending membership with the
/// Tenant level's Admin role, and a <see cref="InvitationKind.FirstAdmin"/> invitation. Its creator is not a member,
/// so acceptance does not re-check them.
/// </summary>
internal sealed class FirstAdminInvitations
{
    private readonly IUserRepository _users;
    private readonly IUserTenantRepository _memberships;
    private readonly IInvitationRepository _invitations;
    private readonly IRoleRepository _roles;
    private readonly IScopeLevelRegistry _levels;
    private readonly IRoleGrantWriter _grants;
    private readonly ISettingsService _settings;
    private readonly IInvitationEmailSender _emailSender;
    private readonly ILogger<FirstAdminInvitations> _logger;

    public FirstAdminInvitations(
        IUserRepository users,
        IUserTenantRepository memberships,
        IInvitationRepository invitations,
        IRoleRepository roles,
        IScopeLevelRegistry levels,
        IRoleGrantWriter grants,
        ISettingsService settings,
        IInvitationEmailSender emailSender,
        ILogger<FirstAdminInvitations> logger)
    {
        _users = users;
        _memberships = memberships;
        _invitations = invitations;
        _roles = roles;
        _levels = levels;
        _grants = grants;
        _settings = settings;
        _emailSender = emailSender;
        _logger = logger;
    }

    /// <summary>
    /// Writes the pending user, membership, Admin role and invitation. Call it inside a transaction: on a failure it
    /// throws <see cref="EnterpriseAbortException"/> with the result, so the transaction rolls back. The role
    /// grant's events are deferred (<see cref="IRoleGrantWriter.PublishGrantedAsync"/> after the commit).
    /// </summary>
    public async Task<FirstAdminInvitation> WriteAsync(TenantDto tenant, string email, Guid creatorUserId, CancellationToken ct)
    {
        var tenantLevel = await _levels.GetAsync(ScopeLevelKeys.Tenant, ct)
            ?? throw new EnterpriseAbortException(OperationResult.Fail("The Tenant level is not registered.", 500));
        var admin = await _roles.GetLevelAdminAsync(tenantLevel.Id, ct);
        if (!admin.Success || admin.Data is null)
        {
            throw new EnterpriseAbortException(OperationResult.Fail(
                "The Tenant level has no built-in Admin role (the auth seeders create it on startup).", 500));
        }

        var user = await _users.AddAsync(new UserDto(Guid.Empty, null, email, email, IsActive: true, RealmName: tenant.RealmName), ct);
        Require(user);
        Require(await _memberships.AddForTenantAsync(
            new UserTenantDto(Guid.Empty, user.Data!.Id, tenant.Id, null, MembershipStatus.Pending), ct));
        var grant = await _grants.GrantAsync(
            user.Data.Id, admin.Data.Id, tenant.Id, RoleAssignmentSource.Invitation, deferEvents: true, cancellationToken: ct);
        Require(grant);

        var token = OpaqueToken.Create();
        var expiresAt = await InvitationLinks.ComputeExpiryAsync(_settings, null, ct);
        var invitation = await _invitations.AddAsync(
            new InvitationDto(Guid.Empty, tenant.Id, email, admin.Data.Id, admin.Data.Name, user.Data.Id, creatorUserId, expiresAt,
                InvitationStatus.Pending, null, null, null, default, InvitationKind.FirstAdmin),
            email.Trim().ToLowerInvariant(), OpaqueToken.Hash(token), ct);
        Require(invitation);

        return new FirstAdminInvitation(invitation.Data!, token, grant.Data!);
    }

    /// <summary>
    /// Sends the invitation and returns its link, for the response of whoever sent it (GU-69 part 3). A send failure
    /// is logged and returned as <c>Sent</c> false; the invitation stays, and the link or a resend delivers it.
    /// </summary>
    public async Task<(bool Sent, string AcceptUrl)> SendAsync(
        InvitationDto invitation, string token, TenantDto tenant, string acceptUrlTemplate, CancellationToken ct)
    {
        var acceptUrl = InvitationLinks.Build(acceptUrlTemplate, token, tenant.Slug);
        try
        {
            await _emailSender.SendAsync(new InvitationEmail(
                invitation.Email, tenant.Name, invitation.RoleName ?? string.Empty, acceptUrl, invitation.ExpiresAt, invitation.Id), ct);
            return (true, acceptUrl);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "First-admin invitation {InvitationId} was saved but its email could not be sent", invitation.Id);
            return (false, acceptUrl);
        }
    }

    private static void Require<T>(OperationResult<T> result)
    {
        if (!result.Success || result.Data is null)
        {
            throw new EnterpriseAbortException(result.AsFailure());
        }
    }
}

/// <summary>
/// The first admin's invitation, its token (only in the email and the sender's response) and the deferred role grant.
/// </summary>
internal sealed record FirstAdminInvitation(InvitationDto Invitation, string Token, RoleGrantResult Grant);

/// <summary>Stops an enterprise organization step (and the caller's transaction, which rolls back) with a result.</summary>
internal sealed class EnterpriseAbortException(OperationResult result) : Exception(result.Message)
{
    public OperationResult Result { get; } = result;
}
