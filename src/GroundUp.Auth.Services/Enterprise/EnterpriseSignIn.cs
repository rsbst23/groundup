using GroundUp.Auth.Core;
using GroundUp.Auth.Core.Dtos;
using GroundUp.Auth.Core.Enums;
using GroundUp.Auth.Data.Abstractions;
using GroundUp.Auth.Services.Identity;
using GroundUp.Auth.Services.Invitations;
using GroundUp.Auth.Services.Roles;
using GroundUp.Core;
using Microsoft.Extensions.Logging;

namespace GroundUp.Auth.Services.Enterprise;

/// <summary>Who signs in on an enterprise organization's host: the user, or the refusal to return.</summary>
internal readonly record struct EnterpriseJoin(UserDto? User, FlowResult? Refusal);

/// <summary>
/// Decides who gets in on an enterprise organization's host (GU-69 part 2, design §5), after the sign-in went through
/// its realm. The user is looked up in that realm without being created; then by their membership there:
/// <list type="bullet">
/// <item>Active: in.</item>
/// <item>Inactive (removed by an admin): refused, <c>ACCESS_REMOVED</c>; never re-added, whatever the join policy.</item>
/// <item>Pending with a pending invitation (the verified email claimed its pending user): the invitation is accepted
/// with its role, under either policy.</item>
/// <item>None (or Pending with no usable invitation): the organization's join policy. Pre-registered only refuses
/// (<c>INVITATION_REQUIRED</c>) and writes nothing; Open creates the user if needed and an Active membership, with the
/// organization's default role when one is set. An expired invitation's role is removed first, so it is not kept.</item>
/// </list>
/// </summary>
internal sealed class EnterpriseSignIn
{
    private readonly SignInUserResolver _users;
    private readonly IUserTenantRepository _memberships;
    private readonly IInvitationRepository _invitations;
    private readonly InvitationAcceptor _acceptor;
    private readonly DefaultRoleAssigner _defaultRoles;
    private readonly IRoleGrantWriter _roleGrantWriter;
    private readonly TenantContext _tenantContext;
    private readonly ILogger<EnterpriseSignIn> _logger;

    public EnterpriseSignIn(
        SignInUserResolver users,
        IUserTenantRepository memberships,
        IInvitationRepository invitations,
        InvitationAcceptor acceptor,
        DefaultRoleAssigner defaultRoles,
        IRoleGrantWriter roleGrantWriter,
        TenantContext tenantContext,
        ILogger<EnterpriseSignIn> logger)
    {
        _users = users;
        _memberships = memberships;
        _invitations = invitations;
        _acceptor = acceptor;
        _defaultRoles = defaultRoles;
        _roleGrantWriter = roleGrantWriter;
        _tenantContext = tenantContext;
        _logger = logger;
    }

    /// <summary>
    /// The user to sign in to <paramref name="tenant"/>, or a refusal. <paramref name="sessionCheck"/> (the
    /// organization's session lifetime) runs before anything is written.
    /// </summary>
    public async Task<EnterpriseJoin> JoinAsync(
        ExternalUserInfo userInfo, TenantDto tenant, Func<Task<FlowResult?>> sessionCheck, CancellationToken cancellationToken = default)
    {
        var user = await _users.FindAsync(userInfo, tenant.RealmName, cancellationToken: cancellationToken);
        var membership = user is null ? null : await MembershipAsync(user.Id, tenant.Id);

        switch (membership?.Status)
        {
            case MembershipStatus.Active:
                return new EnterpriseJoin(user, null);
            case MembershipStatus.Inactive:
                return Refuse(tenant, user, AuthErrorCodes.AccessRemoved,
                    $"Your access to {tenant.Name} was removed. Ask an administrator of {tenant.Name} if you need it back.");
            case MembershipStatus.Pending:
                if (await _invitations.GetPendingForUserAsync(user!.Id, tenant.Id, cancellationToken) is { } invitation)
                {
                    // Accepted in the organization's tenant (role checks, the membership's tenant)
                    _tenantContext.TenantId = tenant.Id;
                    var acceptance = await _acceptor.AcceptAsync(invitation, user.Id, sessionCheck, cancellationToken);
                    if (acceptance.Refusal is { } refusal)
                    {
                        return new EnterpriseJoin(null, refusal);
                    }

                    _logger.LogInformation("Enterprise sign-in: user {UserId} joined tenant {TenantId} by invitation", user.Id, tenant.Id);
                    return new EnterpriseJoin(user, null);
                }

                break;
        }

        if (tenant.JoinPolicy == JoinPolicy.PreRegisteredOnly)
        {
            return Refuse(tenant, user, AuthErrorCodes.InvitationRequired,
                $"{tenant.Name} lets in invited people only. Ask an administrator to invite you.");
        }

        // Open: join, checking the session lifetime before anything is written
        if (await sessionCheck() is { } capReached)
        {
            return new EnterpriseJoin(null, capReached);
        }

        user ??= await _users.ResolveAsync(userInfo, tenant.RealmName, cancellationToken: cancellationToken);
        // The membership repository stamps the current tenant onto new rows; no tenant is selected during a callback
        _tenantContext.TenantId = tenant.Id;
        bool joinedOk;
        string? reason;
        if (membership is null)
        {
            var added = await _memberships.AddAsync(
                new UserTenantDto(Guid.NewGuid(), user.Id, tenant.Id, user.ExternalUserId, MembershipStatus.Active), cancellationToken);
            (joinedOk, reason) = (added.Success, added.Message);
        }
        else
        {
            // A Pending membership whose invitation expired: the role it granted when it was sent goes, so the person
            // joins like anyone else under Open (the default role only); then the same row (unique per user and tenant)
            var removed = await _roleGrantWriter.RemoveBySourceAsync(user.Id, tenant.Id, RoleAssignmentSource.Invitation, cancellationToken);
            if (!removed.Success)
            {
                _logger.LogError("Enterprise sign-in: the expired invitation's role for user {UserId} in tenant {TenantId} could not be removed: {Reason}",
                    user.Id, tenant.Id, removed.Message);
                return new EnterpriseJoin(null, FlowResult.Error("AUTO_JOIN_FAILED", $"Joining {tenant.Name} failed. Please try again.", 500));
            }

            var reactivated = await _memberships.ReactivateMembershipAsync(user.Id, tenant.Id, cancellationToken);
            (joinedOk, reason) = (reactivated.Success, reactivated.Message);
        }

        if (!joinedOk)
        {
            // Two first sign-ins at once: the other made the membership (unique per user and tenant)
            if (await MembershipAsync(user.Id, tenant.Id) is { Status: MembershipStatus.Active })
            {
                return new EnterpriseJoin(user, null);
            }

            _logger.LogError("Enterprise sign-in: user {UserId} could not join tenant {TenantId}: {Reason}", user.Id, tenant.Id, reason);
            return new EnterpriseJoin(null, FlowResult.Error("AUTO_JOIN_FAILED", $"Joining {tenant.Name} failed. Please try again.", 500));
        }

        await _defaultRoles.AssignAsync(user.Id, tenant.Id, cancellationToken);
        _logger.LogInformation("Enterprise sign-in: user {UserId} joined tenant {TenantId} ({JoinPolicy})", user.Id, tenant.Id, tenant.JoinPolicy);
        return new EnterpriseJoin(user, null);
    }

    private EnterpriseJoin Refuse(TenantDto tenant, UserDto? user, string errorCode, string message)
    {
        _logger.LogInformation("Enterprise sign-in refused ({ErrorCode}) in tenant {TenantId} for user {UserId}", errorCode, tenant.Id, user?.Id);
        return new EnterpriseJoin(null, FlowResult.Error(errorCode, message, 403));
    }

    private async Task<UserTenantDto?> MembershipAsync(Guid userId, Guid tenantId)
    {
        var memberships = await _memberships.GetAllMembershipsForUserAsync(userId);
        return memberships.Success ? memberships.Data?.FirstOrDefault(m => m.TenantId == tenantId) : null;
    }
}
