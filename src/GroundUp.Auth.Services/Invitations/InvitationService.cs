using FluentValidation;
using GroundUp.Auth.Core;
using GroundUp.Auth.Core.Dtos;
using GroundUp.Auth.Core.Enums;
using GroundUp.Auth.Data.Abstractions;
using GroundUp.Auth.Services.Events;
using GroundUp.Auth.Services.Membership;
using GroundUp.Auth.Services.Roles;
using GroundUp.Auth.Services.Token;
using GroundUp.Core;
using GroundUp.Core.Abstractions;
using GroundUp.Core.Models;
using GroundUp.Core.Results;
using GroundUp.Data.Abstractions;
using GroundUp.Services.Validation;
using Microsoft.Extensions.Logging;

namespace GroundUp.Auth.Services.Invitations;

/// <summary>
/// Default <see cref="IInvitationService"/>. The permission is checked by the authorization proxy;
/// this class checks the role-grant rules, the tenant kind and the membership state, and writes the
/// pending user, membership, role and invitation in one transaction.
/// </summary>
internal sealed class InvitationService : IInvitationService
{
    private readonly ICurrentUser _currentUser;
    private readonly ITenantContext _tenantContext;
    private readonly ITenantRepository _tenantRepository;
    private readonly IUserRepository _userRepository;
    private readonly IUserTenantRepository _userTenantRepository;
    private readonly IInvitationRepository _invitationRepository;
    private readonly IRoleGrantWriter _roleGrantWriter;
    private readonly RoleGrantPolicy _rolePolicy;
    private readonly ScopeAccessRevoker _accessRevoker;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ISettingsService _settingsService;
    private readonly IInvitationEmailSender _emailSender;
    private readonly IValidator<CreateInvitationDto> _validator;
    private readonly ILogger<InvitationService> _logger;

    public InvitationService(
        ICurrentUser currentUser,
        ITenantContext tenantContext,
        ITenantRepository tenantRepository,
        IUserRepository userRepository,
        IUserTenantRepository userTenantRepository,
        IInvitationRepository invitationRepository,
        IRoleGrantWriter roleGrantWriter,
        RoleGrantPolicy rolePolicy,
        ScopeAccessRevoker accessRevoker,
        IUnitOfWork unitOfWork,
        ISettingsService settingsService,
        IInvitationEmailSender emailSender,
        IValidator<CreateInvitationDto> validator,
        ILogger<InvitationService> logger)
    {
        _currentUser = currentUser;
        _tenantContext = tenantContext;
        _tenantRepository = tenantRepository;
        _userRepository = userRepository;
        _userTenantRepository = userTenantRepository;
        _invitationRepository = invitationRepository;
        _roleGrantWriter = roleGrantWriter;
        _rolePolicy = rolePolicy;
        _accessRevoker = accessRevoker;
        _unitOfWork = unitOfWork;
        _settingsService = settingsService;
        _emailSender = emailSender;
        _validator = validator;
        _logger = logger;
    }

    // ── Create ────────────────────────────────────────────────────

    /// <inheritdoc />
    public async Task<OperationResult<SentInvitationDto>> CreateAsync(
        CreateInvitationDto request, CancellationToken cancellationToken = default)
    {
        var tenantResult = await GetCurrentTenantAsync(cancellationToken);
        if (!tenantResult.Success)
        {
            return Fail<SentInvitationDto, TenantDto>(tenantResult);
        }

        var tenant = tenantResult.Data!;

        var validation = await _validator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
        {
            return validation.ToFailure<SentInvitationDto>(validation.Errors[0].ErrorMessage);
        }

        var roleResult = await GetGrantableRoleAsync(request.RoleId, tenant.Id, cancellationToken);
        if (!roleResult.Success)
        {
            return Fail<SentInvitationDto, RoleDto>(roleResult);
        }

        var role = roleResult.Data!;

        var acceptUrl = await GetAcceptUrlTemplateAsync(tenant, cancellationToken);
        if (acceptUrl is null)
        {
            return UrlNotConfigured<SentInvitationDto>();
        }

        var email = request.Email!.Trim();
        var normalizedEmail = Normalize(email);
        var expiresAt = await ComputeExpiryAsync(request.ExpiresAt, cancellationToken);
        var token = OpaqueToken.Create();
        var callerId = _currentUser.UserId;

        InvitationDto? invitation = null;
        RoleGrantResult? grant = null;
        OperationResult transaction;
        try
        {
            transaction = await _unitOfWork.ExecuteInTransactionAsync(async ct =>
            {
                var userId = await FindOrCreateInviteeAsync(email, tenant, ct);
                await EnsurePendingMembershipAsync(userId, tenant.Id, ct);

                var granted = await _roleGrantWriter.GrantAsync(
                    userId, role.Id, tenant.Id, RoleAssignmentSource.Invitation, deferEvents: true, cancellationToken: ct);
                if (!granted.Success || granted.Data is null)
                {
                    throw new AbortException(granted.AsFailure());
                }

                grant = granted.Data;

                var added = await _invitationRepository.AddAsync(
                    new InvitationDto(Guid.Empty, tenant.Id, email, role.Id, role.Name, userId, callerId, expiresAt,
                        InvitationStatus.Pending, null, null, null, default),
                    normalizedEmail, OpaqueToken.Hash(token), ct);
                if (!added.Success || added.Data is null)
                {
                    throw new AbortException(added.StatusCode == 409
                        ? InvitationPending()
                        : added.AsFailure());
                }

                invitation = added.Data;
            }, cancellationToken);
        }
        catch (AbortException abort)
        {
            return Fail<SentInvitationDto>(abort.Result);
        }

        if (!transaction.Success)
        {
            // A unique violation at commit: a concurrent invitation for the same email won
            return transaction.StatusCode == 409 ? Fail<SentInvitationDto>(InvitationPending()) : Fail<SentInvitationDto>(transaction);
        }

        await _roleGrantWriter.PublishGrantedAsync(grant!, cancellationToken);
        var link = await SendAsync(invitation!, tenant, token, acceptUrl, cancellationToken);

        _logger.LogInformation(
            "Invitation {InvitationId} created in tenant {TenantId} by {CallerId}", invitation!.Id, tenant.Id, callerId);
        return OperationResult<SentInvitationDto>.Ok(new SentInvitationDto(invitation, link), statusCode: 201);
    }

    /// <inheritdoc />
    public async Task<OperationResult<List<InvitationBatchItemDto>>> CreateManyAsync(
        CreateInvitationsDto request, CancellationToken cancellationToken = default)
    {
        var emails = (request.Emails ?? [])
            .Select(e => e?.Trim() ?? string.Empty)
            .Where(e => e.Length > 0)
            .DistinctBy(Normalize)
            .ToList();
        if (emails.Count == 0 || emails.Count > CreateInvitationsDto.MaxEmails)
        {
            return OperationResult<List<InvitationBatchItemDto>>.BadRequest(
                $"Give between 1 and {CreateInvitationsDto.MaxEmails} email addresses.");
        }

        var results = new List<InvitationBatchItemDto>(emails.Count);
        foreach (var email in emails)
        {
            var single = new CreateInvitationDto(email, request.RoleId, request.ExpiresAt);
            var validation = await _validator.ValidateAsync(single, cancellationToken);
            if (validation.Errors.FirstOrDefault(e => e.PropertyName == nameof(CreateInvitationDto.Email)) is { } emailError)
            {
                results.Add(new InvitationBatchItemDto(email, "invalid", Message: emailError.ErrorMessage));
                continue;
            }

            var created = await CreateAsync(single, cancellationToken);
            if (created.Success)
            {
                results.Add(new InvitationBatchItemDto(email, "created", created.Data!.Invitation, AcceptUrl: created.Data.AcceptUrl));
                continue;
            }

            var outcome = created.ErrorCode switch
            {
                AuthErrorCodes.AlreadyMember => "alreadyMember",
                AuthErrorCodes.InvitationPending => "alreadyInvited",
                _ => null
            };
            if (outcome is not null)
            {
                results.Add(new InvitationBatchItemDto(email, outcome, Message: created.Message));
            }
            else if (!results.Any(r => r.Outcome == "created"))
            {
                // The role, the accept URL or the tenant: the same for every email, so the whole request is refused
                return created.AsFailure<List<InvitationBatchItemDto>>();
            }
            else
            {
                results.Add(new InvitationBatchItemDto(email, "refused", Message: created.Message));
            }
        }

        return OperationResult<List<InvitationBatchItemDto>>.Ok(results);
    }

    /// <summary>
    /// The invitee (GU-68 Requirement 6.3): when exactly one user has the email, that user; else an
    /// unlinked pending user with the email; else a new pending user. Refuses when any user with the
    /// email is already an Active member.
    /// </summary>
    private async Task<Guid> FindOrCreateInviteeAsync(string email, TenantDto tenant, CancellationToken ct)
    {
        // Users of the organization's realm only (GU-69): an enterprise organization's invitee is never a shared-realm
        // user or another realm's, and a standard organization's never an enterprise realm's
        var tenantId = tenant.Id;
        var candidates = (await _userRepository.GetAllByEmailAsync(email, tenant.RealmName, ct)).Data ?? [];

        foreach (var candidate in candidates)
        {
            var membership = await GetMembershipAsync(candidate.Id, tenantId, ct);
            if (membership is { Status: MembershipStatus.Active })
            {
                throw new AbortException(OperationResult.Fail(
                    "This person is already a member of the organization.", 409, AuthErrorCodes.AlreadyMember));
            }
        }

        if (candidates.Count == 1)
        {
            return candidates[0].Id;
        }

        var pending = candidates.FirstOrDefault(c => c.ExternalUserId is null);
        if (pending is not null)
        {
            return pending.Id;
        }

        var created = await _userRepository.AddAsync(
            new UserDto(Guid.Empty, null, email, email, IsActive: true, RealmName: tenant.RealmName), ct);
        if (!created.Success || created.Data is null)
        {
            throw new AbortException(created.AsFailure());
        }

        return created.Data.Id;
    }

    private async Task EnsurePendingMembershipAsync(Guid userId, Guid tenantId, CancellationToken ct)
    {
        var membership = await GetMembershipAsync(userId, tenantId, ct);
        switch (membership?.Status)
        {
            case MembershipStatus.Active:
                throw new AbortException(OperationResult.Fail(
                    "This person is already a member of the organization.", 409, AuthErrorCodes.AlreadyMember));
            case MembershipStatus.Pending:
                throw new AbortException(InvitationPending());
            case MembershipStatus.Inactive:
                var reopened = await _userTenantRepository.MarkPendingAsync(userId, tenantId, ct);
                if (!reopened.Success)
                {
                    throw new AbortException(reopened);
                }

                break;
            default:
                var added = await _userTenantRepository.AddForTenantAsync(
                    new UserTenantDto(Guid.Empty, userId, tenantId, null, MembershipStatus.Pending), ct);
                if (!added.Success)
                {
                    throw new AbortException(added.StatusCode == 409
                        ? InvitationPending()
                        : added.AsFailure());
                }

                break;
        }
    }

    // ── List, resend, revoke ──────────────────────────────────────

    /// <inheritdoc />
    public async Task<OperationResult<PaginatedData<InvitationDto>>> ListAsync(
        FilterParams filterParams, CancellationToken cancellationToken = default)
    {
        var tenantId = _tenantContext.TenantId;
        if (tenantId == Guid.Empty)
        {
            return OperationResult<PaginatedData<InvitationDto>>.Fail(
                "A tenant must be selected to list invitations.", 403, ErrorCodes.TenantRequired);
        }

        return await _invitationRepository.ListAsync(tenantId, filterParams, cancellationToken);
    }

    /// <inheritdoc />
    public async Task<OperationResult<SentInvitationDto>> ResendAsync(Guid invitationId, CancellationToken cancellationToken = default)
    {
        var tenantResult = await GetCurrentTenantAsync(cancellationToken);
        if (!tenantResult.Success)
        {
            return Fail<SentInvitationDto, TenantDto>(tenantResult);
        }

        var tenant = tenantResult.Data!;
        var existing = await _invitationRepository.GetByIdAsync(tenant.Id, invitationId, cancellationToken);
        if (!existing.Success || existing.Data is null)
        {
            return OperationResult<SentInvitationDto>.NotFound("Invitation not found.");
        }

        if (existing.Data.Status is not (InvitationStatus.Pending or InvitationStatus.Expired))
        {
            return OperationResult<SentInvitationDto>.Fail("Only a pending or expired invitation can be resent.", 409, ErrorCodes.Conflict);
        }

        // Resending re-issues the grant, so the resender must be allowed to grant the role
        var roleResult = await GetGrantableRoleAsync(existing.Data.RoleId, tenant.Id, cancellationToken);
        if (!roleResult.Success)
        {
            return Fail<SentInvitationDto, RoleDto>(roleResult);
        }

        var acceptUrl = await GetAcceptUrlTemplateAsync(tenant, cancellationToken);
        if (acceptUrl is null)
        {
            return UrlNotConfigured<SentInvitationDto>();
        }

        var token = OpaqueToken.Create();
        var expiresAt = await ComputeExpiryAsync(null, cancellationToken);
        var reissued = await _invitationRepository.ReissueAsync(
            tenant.Id, invitationId, OpaqueToken.Hash(token), expiresAt, _currentUser.UserId, cancellationToken);
        if (!reissued.Success)
        {
            return Fail<SentInvitationDto>(reissued);
        }

        var invitation = (await _invitationRepository.GetByIdAsync(tenant.Id, invitationId, cancellationToken)).Data!;
        var link = await SendAsync(invitation, tenant, token, acceptUrl, cancellationToken);

        _logger.LogInformation("Invitation {InvitationId} resent by {CallerId}", invitationId, _currentUser.UserId);
        return OperationResult<SentInvitationDto>.Ok(new SentInvitationDto(invitation, link));
    }

    /// <inheritdoc />
    public async Task<OperationResult> RevokeAsync(Guid invitationId, CancellationToken cancellationToken = default)
    {
        var tenantId = _tenantContext.TenantId;
        if (tenantId == Guid.Empty)
        {
            return OperationResult.Fail("A tenant must be selected to revoke invitations.", 403, ErrorCodes.TenantRequired);
        }

        var existing = await _invitationRepository.GetByIdAsync(tenantId, invitationId, cancellationToken);
        if (!existing.Success || existing.Data is null)
        {
            return OperationResult.NotFound("Invitation not found.");
        }

        var invitation = existing.Data;
        List<UserRoleDto> removedRoles = [];
        OperationResult transaction;
        try
        {
            transaction = await _unitOfWork.ExecuteInTransactionAsync(async ct =>
            {
                var revoked = await _invitationRepository.RevokeAsync(tenantId, invitationId, _currentUser.UserId, ct);
                if (!revoked.Success)
                {
                    throw new AbortException(revoked);
                }

                // A membership still waiting on this invitation goes, with every role it was given.
                // A member who became Active another way keeps their access.
                var membership = await GetMembershipAsync(invitation.UserId, tenantId, ct);
                if (membership is { Status: MembershipStatus.Pending })
                {
                    var deactivated = await _userTenantRepository.DeactivateMembershipAsync(invitation.UserId, tenantId, ct);
                    if (!deactivated.Success)
                    {
                        throw new AbortException(deactivated.AsFailure());
                    }

                    removedRoles = deactivated.Data ?? [];
                }
            }, cancellationToken);
        }
        catch (AbortException abort)
        {
            return abort.Result;
        }

        if (!transaction.Success)
        {
            return transaction;
        }

        if (removedRoles.Count > 0)
        {
            await _accessRevoker.EndAccessAsync(invitation.UserId, tenantId, removedRoles, cancellationToken);
        }

        await _accessRevoker.PublishSafelyAsync(
            new InvitationRevoked { InvitationId = invitationId, InvitedUserId = invitation.UserId, TenantId = tenantId, UserId = _currentUser.UserId },
            cancellationToken);

        _logger.LogInformation("Invitation {InvitationId} revoked by {CallerId}", invitationId, _currentUser.UserId);
        return OperationResult.Ok();
    }

    // ── Shared steps ──────────────────────────────────────────────

    /// <summary>The current tenant, standard or enterprise (GU-69 part 2).</summary>
    private async Task<OperationResult<TenantDto>> GetCurrentTenantAsync(CancellationToken cancellationToken)
    {
        var tenantId = _tenantContext.TenantId;
        if (tenantId == Guid.Empty)
        {
            return OperationResult<TenantDto>.Fail("A tenant must be selected to manage invitations.", 403, ErrorCodes.TenantRequired);
        }

        var tenants = await _tenantRepository.GetByIdsBypassFilterAsync([tenantId], cancellationToken);
        var tenant = tenants.Success ? tenants.Data?.FirstOrDefault() : null;
        if (tenant is null)
        {
            return OperationResult<TenantDto>.NotFound("Organization not found.");
        }

        return OperationResult<TenantDto>.Ok(tenant);
    }

    /// <summary>A role of the tenant that the caller may grant.</summary>
    private async Task<OperationResult<RoleDto>> GetGrantableRoleAsync(Guid roleId, Guid tenantId, CancellationToken cancellationToken)
    {
        // G1: a role of the tenant, of a tenant above it or of System, assignable at the Tenant level
        var role = await _rolePolicy.FindAssignableInTenantAsync(roleId, tenantId, cancellationToken);
        if (!role.Success || role.Data is null)
        {
            return role.AsFailure<RoleDto>();
        }

        var check = await _rolePolicy.CheckAsync(
            _currentUser.UserId, Guid.Empty, role.Data, RoleChange.Assign, RoleAssignmentSource.Invitation, cancellationToken);
        return check.Success ? OperationResult<RoleDto>.Ok(role.Data) : Fail<RoleDto>(check);
    }

    private async Task<UserTenantDto?> GetMembershipAsync(Guid userId, Guid tenantId, CancellationToken ct)
    {
        var memberships = await _userTenantRepository.GetAllMembershipsForUserAsync(userId, ct);
        return memberships.Success ? memberships.Data?.FirstOrDefault(m => m.TenantId == tenantId) : null;
    }

    private Task<string?> GetAcceptUrlTemplateAsync(TenantDto tenant, CancellationToken cancellationToken)
        => InvitationLinks.GetAcceptUrlTemplateForAsync(_settingsService, tenant, cancellationToken);

    private Task<DateTime> ComputeExpiryAsync(DateTime? requested, CancellationToken cancellationToken)
        => InvitationLinks.ComputeExpiryAsync(_settingsService, requested, cancellationToken);

    /// <summary>
    /// Builds the link, hands it to the email sender and returns it, for the sender's response (GU-69 part 3). A send
    /// failure is logged; the invitation stays, and the returned link or a resend delivers it.
    /// </summary>
    private async Task<string> SendAsync(InvitationDto invitation, TenantDto tenant, string token, string template, CancellationToken cancellationToken)
    {
        var acceptUrl = InvitationLinks.Build(template, token, tenant.Slug);

        try
        {
            await _emailSender.SendAsync(new InvitationEmail(
                invitation.Email, tenant.Name, invitation.RoleName ?? string.Empty, acceptUrl, invitation.ExpiresAt, invitation.Id),
                cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "Invitation {InvitationId} was saved but its email could not be sent", invitation.Id);
        }

        return acceptUrl;
    }

    private static string Normalize(string email) => email.Trim().ToLowerInvariant();

    private static OperationResult InvitationPending() => OperationResult.Fail(
        "This email already has a pending invitation to the organization. Resend or revoke it instead.",
        409, AuthErrorCodes.InvitationPending);

    private static OperationResult<T> UrlNotConfigured<T>() => OperationResult<T>.Fail(
        $"Invitations cannot be sent until the {InvitationSettingKeys.AcceptUrl} setting is configured with a {InvitationSettingKeys.TokenPlaceholder} placeholder.",
        422, AuthErrorCodes.InvitationUrlNotConfigured);

    private static OperationResult<T> Fail<T>(OperationResult source)
        => source.AsFailure<T>();

    private static OperationResult<T> Fail<T, TSource>(OperationResult<TSource> source)
        => source.AsFailure<T>();

    /// <summary>Stops the transaction with a business result; it rolls back.</summary>
    private sealed class AbortException(OperationResult result) : Exception(result.Message)
    {
        public OperationResult Result { get; } = result;
    }
}
