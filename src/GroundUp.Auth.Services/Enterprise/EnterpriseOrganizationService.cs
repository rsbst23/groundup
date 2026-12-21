using FluentValidation;
using GroundUp.Auth.Core;
using GroundUp.Auth.Core.Abstractions;
using GroundUp.Auth.Core.Dtos;
using GroundUp.Auth.Core.Enums;
using GroundUp.Auth.Data.Abstractions;
using GroundUp.Auth.Services.ClientKeys;
using GroundUp.Auth.Services.Configuration;
using GroundUp.Auth.Services.Invitations;
using GroundUp.Auth.Services.Membership;
using GroundUp.Auth.Services.Roles;
using GroundUp.Auth.Services.Token;
using GroundUp.Core;
using GroundUp.Core.Abstractions;
using GroundUp.Core.Results;
using GroundUp.Data.Abstractions;
using GroundUp.Services.Validation;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace GroundUp.Auth.Services.Enterprise;

/// <summary>
/// Default implementation of <see cref="IEnterpriseOrganizationService"/> (GU-69, design §7). Creating one: who,
/// configured, validation; then the Provisioning tenant (under a lock, so the limits are exact); the realm; its app
/// client; the first admin; Active; then the role grant's events and the email. A failure undoes the finished steps,
/// newest first, and anything an undo leaves is removed by the provisioning sweep.
/// </summary>
internal sealed class EnterpriseOrganizationService : IEnterpriseOrganizationService
{
    private const string DefaultDomainSettingKey = "auth.application.default-domain";

    private readonly ICurrentUser _currentUser;
    private readonly IPermissionService _permissions;
    private readonly IUserRepository _users;
    private readonly IIdentityProviderAdminService _identityProviderAdmin;
    private readonly IIdentityProviderProvisioner _provisioner;
    private readonly IEnterpriseOrganizationRepository _repository;
    private readonly IInvitationRepository _invitations;
    private readonly IUserTenantRepository _memberships;
    private readonly FirstAdminInvitations _firstAdmins;
    private readonly PublishedClientKeys _publishedKeys;
    private readonly IRoleGrantWriter _grants;
    private readonly ScopeAccessRevoker _accessRevoker;
    private readonly EnterpriseRealmSettingsResolver _realmSettings;
    private readonly ISettingsService _settings;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IValidator<CreateEnterpriseOrganizationDto> _validator;
    private readonly ReservedSlugs _reservedSlugs;
    private readonly IOptionsMonitor<KeycloakOptions> _keycloak;
    private readonly IOptions<AuthOptions> _authOptions;
    private readonly ILogger<EnterpriseOrganizationService> _logger;

    public EnterpriseOrganizationService(
        ICurrentUser currentUser,
        IPermissionService permissions,
        IUserRepository users,
        IIdentityProviderAdminService identityProviderAdmin,
        IIdentityProviderProvisioner provisioner,
        IEnterpriseOrganizationRepository repository,
        IInvitationRepository invitations,
        IUserTenantRepository memberships,
        FirstAdminInvitations firstAdmins,
        IRoleGrantWriter grants,
        ScopeAccessRevoker accessRevoker,
        EnterpriseRealmSettingsResolver realmSettings,
        ISettingsService settings,
        IUnitOfWork unitOfWork,
        IValidator<CreateEnterpriseOrganizationDto> validator,
        ReservedSlugs reservedSlugs,
        IOptionsMonitor<KeycloakOptions> keycloak,
        IOptions<AuthOptions> authOptions,
        PublishedClientKeys publishedKeys,
        ILogger<EnterpriseOrganizationService> logger)
    {
        _publishedKeys = publishedKeys;
        _currentUser = currentUser;
        _permissions = permissions;
        _users = users;
        _identityProviderAdmin = identityProviderAdmin;
        _provisioner = provisioner;
        _repository = repository;
        _invitations = invitations;
        _memberships = memberships;
        _firstAdmins = firstAdmins;
        _grants = grants;
        _accessRevoker = accessRevoker;
        _realmSettings = realmSettings;
        _settings = settings;
        _unitOfWork = unitOfWork;
        _validator = validator;
        _reservedSlugs = reservedSlugs;
        _keycloak = keycloak;
        _authOptions = authOptions;
        _logger = logger;
    }

    /// <inheritdoc />
    public async Task<OperationResult<EnterpriseCreationOptionsDto>> GetCreationOptionsAsync(CancellationToken cancellationToken = default)
    {
        var caller = await CheckCallerAsync(cancellationToken);
        var configuration = await CheckConfiguredAsync(cancellationToken);
        var pattern = configuration.Data is { } configured ? OrganizationAddress.OriginOf(configured.PublicUrl, "{slug}") : null;

        if (!caller.Success)
        {
            return caller.StatusCode == 401
                ? caller.AsFailure<EnterpriseCreationOptionsDto>()
                : OperationResult<EnterpriseCreationOptionsDto>.Ok(new EnterpriseCreationOptionsDto(false, caller.ErrorCode, pattern));
        }

        return OperationResult<EnterpriseCreationOptionsDto>.Ok(configuration.Success
            ? new EnterpriseCreationOptionsDto(true, null, pattern)
            : new EnterpriseCreationOptionsDto(false, configuration.ErrorCode, pattern));
    }

    /// <inheritdoc />
    public async Task<OperationResult<EnterpriseOrganizationDto>> CreateAsync(
        CreateEnterpriseOrganizationDto request, CancellationToken cancellationToken = default)
    {
        // 1. Who comes first: a caller who may not create one learns nothing about the configuration or the rules
        var caller = await CheckCallerAsync(cancellationToken);
        if (!caller.Success)
        {
            return caller.AsFailure<EnterpriseOrganizationDto>();
        }

        // 2. Configured
        var configuration = await CheckConfiguredAsync(cancellationToken);
        if (!configuration.Success)
        {
            return configuration.AsFailure<EnterpriseOrganizationDto>();
        }

        // 3. Validation
        var validation = await _validator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
        {
            return validation.ToFailure<EnterpriseOrganizationDto>();
        }

        var name = request.Name!.Trim();
        var slug = request.Slug!.Trim();
        var email = request.FirstAdminEmail!.Trim();
        if (_reservedSlugs.IsReserved(slug))
        {
            return OperationResult<EnterpriseOrganizationDto>.FieldFailure(
                "slug", "This slug is reserved for one of the application's pages. Choose another.", "SlugReserved");
        }

        // 4. The Provisioning tenant, under the lock
        var added = await AddProvisioningTenantAsync(name, slug, caller.Data!, cancellationToken);
        if (!added.Success)
        {
            return added.AsFailure<EnterpriseOrganizationDto>();
        }

        var tenant = added.Data!;
        var realmName = tenant.RealmName!;
        var undo = new UndoStack(_logger, tenant.Id, realmName);
        undo.Push("remove the organization's rows", ct => _unitOfWork.ExecuteInTransactionAsync(
            async c => Require(await _repository.RemoveProvisioningAsync(tenant.Id, c)), ct));

        FirstAdminInvitation firstAdmin;
        try
        {
            // 5. The realm; its undo is recorded first, so a create that failed after Keycloak made the realm still removes it (G5)
            undo.Push("delete the realm", ct => _provisioner.DeleteRealmAsync(realmName, ct));
            var realm = await _provisioner.CreateRealmAsync(
                new EnterpriseRealmSpec(realmName, name, await _realmSettings.GetAsync(tenant.Id, cancellationToken),
                    await GetStringAsync(EnterpriseSettingKeys.SmtpPassword, cancellationToken)),
                cancellationToken);
            if (!realm.Success)
            {
                return await undo.RunAsync<EnterpriseOrganizationDto>(realm);
            }

            // 6. The app client, on the organization's host only
            var origin = OrganizationAddress.OriginOf(configuration.Data!.PublicUrl, slug);
            var client = await _provisioner.CreateAppClientAsync(realmName, new AppClientSpec(
                configuration.Data.AppClientId,
                [OrganizationAddress.CallbackOf(origin, _authOptions.Value.CallbackPath)],
                [OrganizationAddress.PostLogoutOf(origin)],
                [origin],
                // GU-143: the API's published keys, so the new client authenticates it from the start
                await _publishedKeys.ListAsync(ClientKeyPurpose.KeycloakClients, cancellationToken)), cancellationToken);
            if (!client.Success)
            {
                return await undo.RunAsync<EnterpriseOrganizationDto>(client);
            }

            // 7. The first admin
            FirstAdminInvitation? written = null;
            OperationResult transaction;
            try
            {
                transaction = await _unitOfWork.ExecuteInTransactionAsync(
                    async ct => written = await _firstAdmins.WriteAsync(tenant, email, caller.Data!.UserId, ct), cancellationToken);
            }
            catch (EnterpriseAbortException failure)
            {
                return await undo.RunAsync<EnterpriseOrganizationDto>(failure.Result);
            }

            if (!transaction.Success || written is null)
            {
                return await undo.RunAsync<EnterpriseOrganizationDto>(transaction);
            }

            firstAdmin = written;

            // 8. Active
            var activated = await _repository.ActivateAsync(tenant.Id, cancellationToken);
            if (!activated.Success)
            {
                return await undo.RunAsync<EnterpriseOrganizationDto>(activated);
            }
        }
        catch (Exception)
        {
            await undo.RunAsync<EnterpriseOrganizationDto>(OperationResult.Fail("Creating the organization failed.", 500));
            throw;
        }

        // After Active only, so a failure before this point sends nothing and publishes nothing (G1)
        await _grants.PublishGrantedAsync(firstAdmin.Grant, cancellationToken);
        var acceptUrl = OrganizationAddress.AcceptUrlOf(configuration.Data.AcceptUrlTemplate, configuration.Data.PublicUrl, slug);
        var (sent, firstAdminLink) = await _firstAdmins.SendAsync(firstAdmin.Invitation, firstAdmin.Token, tenant, acceptUrl, cancellationToken);

        _logger.LogInformation(
            "Enterprise organization {TenantId} created by {CallerId}: realm {RealmName}, first-admin invitation {InvitationId}",
            tenant.Id, caller.Data!.UserId, realmName, firstAdmin.Invitation.Id);

        return OperationResult<EnterpriseOrganizationDto>.Ok(
            new EnterpriseOrganizationDto(tenant.Id, name, slug, OrganizationAddress.OriginOf(configuration.Data.PublicUrl, slug), email, sent, firstAdminLink),
            statusCode: 201);
    }

    /// <inheritdoc />
    public async Task<OperationResult<InvitationDto>> GetFirstAdminInvitationAsync(Guid tenantId, CancellationToken cancellationToken = default)
    {
        var admin = await RequireFirstAdminManagerAsync(tenantId, cancellationToken);
        if (!admin.Success)
        {
            return admin.AsFailure<InvitationDto>();
        }

        var tenant = await _repository.GetAsync(tenantId, cancellationToken);
        return tenant.Success
            ? await _repository.GetFirstAdminInvitationAsync(tenantId, cancellationToken)
            : tenant.AsFailure<InvitationDto>();
    }

    /// <inheritdoc />
    public async Task<OperationResult<List<CreatedEnterpriseOrganizationDto>>> ListCreatedByMeAsync(CancellationToken cancellationToken = default)
    {
        var userId = _currentUser.UserId;
        if (userId == Guid.Empty)
        {
            return OperationResult<List<CreatedEnterpriseOrganizationDto>>.Unauthorized();
        }

        var publicUrl = OrganizationAddress.ParsePublicUrl(
            await GetStringAsync(EnterpriseSettingKeys.PublicUrl, cancellationToken),
            await GetStringAsync(DefaultDomainSettingKey, cancellationToken));
        var created = new List<CreatedEnterpriseOrganizationDto>();
        // At most auth.enterprise.max-per-creator of them, so one invitation read each is fine
        foreach (var tenant in await _repository.ListCreatedByAsync(userId.ToString(), cancellationToken))
        {
            var invitation = await _repository.GetFirstAdminInvitationAsync(tenant.Id, cancellationToken);
            created.Add(new CreatedEnterpriseOrganizationDto(
                tenant.Id, tenant.Name, tenant.Slug,
                publicUrl is null ? null : OrganizationAddress.OriginOf(publicUrl, tenant.Slug),
                invitation.Success ? invitation.Data : null));
        }

        return OperationResult<List<CreatedEnterpriseOrganizationDto>>.Ok(created);
    }

    /// <inheritdoc />
    public async Task<OperationResult<EnterpriseRealmStatusDto>> GetRealmStatusAsync(Guid tenantId, CancellationToken cancellationToken = default)
    {
        var admin = await RequireFirstAdminManagerAsync(tenantId, cancellationToken);
        if (!admin.Success)
        {
            return admin.AsFailure<EnterpriseRealmStatusDto>();
        }

        var tenant = await _repository.GetAsync(tenantId, cancellationToken);
        if (!tenant.Success || tenant.Data is null)
        {
            return tenant.AsFailure<EnterpriseRealmStatusDto>();
        }

        var console = tenant.Data.RealmName is { } realmName ? _provisioner.ConsoleUrl(realmName) : null;
        return OperationResult<EnterpriseRealmStatusDto>.Ok(new EnterpriseRealmStatusDto(tenant.Data.RegistrationClosedAt, console));
    }

    /// <inheritdoc />
    public async Task<OperationResult<SentInvitationDto>> ResendFirstAdminInvitationAsync(Guid tenantId, CancellationToken cancellationToken = default)
    {
        var context = await GetInvitationContextAsync(tenantId, cancellationToken);
        if (!context.Success)
        {
            return context.AsFailure<SentInvitationDto>();
        }

        var (tenant, configuration) = context.Data!;
        var existing = await _repository.GetFirstAdminInvitationAsync(tenantId, cancellationToken);
        if (!existing.Success || existing.Data is not { Status: InvitationStatus.Pending or InvitationStatus.Expired } invitation)
        {
            return OperationResult<SentInvitationDto>.Fail("The organization has no pending first-admin invitation.", 409, ErrorCodes.Conflict);
        }

        var token = OpaqueToken.Create();
        var expiresAt = await InvitationLinks.ComputeExpiryAsync(_settings, null, cancellationToken);
        var reissued = await _invitations.ReissueAsync(
            tenantId, invitation.Id, OpaqueToken.Hash(token), expiresAt, _currentUser.UserId, cancellationToken);
        if (!reissued.Success)
        {
            return reissued.AsFailure<SentInvitationDto>();
        }

        var updated = (await _repository.GetFirstAdminInvitationAsync(tenantId, cancellationToken)).Data!;
        var (_, link) = await _firstAdmins.SendAsync(updated, token, tenant,
            OrganizationAddress.AcceptUrlOf(configuration.AcceptUrlTemplate, configuration.PublicUrl, tenant.Slug), cancellationToken);

        _logger.LogInformation("First-admin invitation {InvitationId} of {TenantId} resent by {CallerId}", invitation.Id, tenantId, _currentUser.UserId);
        return OperationResult<SentInvitationDto>.Ok(new SentInvitationDto(updated, link));
    }

    /// <inheritdoc />
    public async Task<OperationResult> RevokeFirstAdminInvitationAsync(Guid tenantId, CancellationToken cancellationToken = default)
    {
        var admin = await RequireFirstAdminManagerAsync(tenantId, cancellationToken);
        if (!admin.Success)
        {
            return admin;
        }

        var existing = await _repository.GetFirstAdminInvitationAsync(tenantId, cancellationToken);
        if (!existing.Success || existing.Data is not { Status: InvitationStatus.Pending or InvitationStatus.Expired } invitation)
        {
            return OperationResult.Fail("The organization has no pending first-admin invitation.", 409, ErrorCodes.Conflict);
        }

        List<UserRoleDto> removedRoles = [];
        var transaction = await _unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            Require(await _invitations.RevokeAsync(tenantId, invitation.Id, _currentUser.UserId, ct));
            var deactivated = await _memberships.DeactivateMembershipAsync(invitation.UserId, tenantId, ct);
            Require(deactivated.Success ? OperationResult.Ok() : deactivated.AsFailure());
            removedRoles = deactivated.Data ?? [];
        }, cancellationToken);
        if (!transaction.Success)
        {
            return transaction;
        }

        if (removedRoles.Count > 0)
        {
            await _accessRevoker.EndAccessAsync(invitation.UserId, tenantId, removedRoles, cancellationToken);
        }

        _logger.LogInformation("First-admin invitation {InvitationId} of {TenantId} revoked by {CallerId}", invitation.Id, tenantId, _currentUser.UserId);
        return OperationResult.Ok();
    }

    /// <inheritdoc />
    public async Task<OperationResult<SentInvitationDto>> CreateFirstAdminInvitationAsync(
        Guid tenantId, string? email, CancellationToken cancellationToken = default)
    {
        var context = await GetInvitationContextAsync(tenantId, cancellationToken);
        if (!context.Success)
        {
            return context.AsFailure<SentInvitationDto>();
        }

        var (tenant, configuration) = context.Data!;
        var validation = await _validator.ValidateAsync(
            new CreateEnterpriseOrganizationDto(tenant.Name, tenant.Slug, email), cancellationToken);
        if (!validation.IsValid)
        {
            return validation.ToFailure<SentInvitationDto>();
        }

        if (await _repository.HasActiveMemberAsync(tenantId, cancellationToken))
        {
            return OperationResult<SentInvitationDto>.Fail("The organization already has an admin; its members invite others.", 409, ErrorCodes.Conflict);
        }

        FirstAdminInvitation? written = null;
        OperationResult transaction;
        try
        {
            transaction = await _unitOfWork.ExecuteInTransactionAsync(
                async ct => written = await _firstAdmins.WriteAsync(tenant, email!.Trim(), _currentUser.UserId, ct), cancellationToken);
        }
        catch (EnterpriseAbortException failure)
        {
            return failure.Result.AsFailure<SentInvitationDto>();
        }

        if (!transaction.Success || written is null)
        {
            // The one-first-admin index: another is pending
            return transaction.StatusCode == 409
                ? OperationResult<SentInvitationDto>.Fail("The organization already has a pending first-admin invitation.", 409, AuthErrorCodes.InvitationPending)
                : transaction.AsFailure<SentInvitationDto>();
        }

        await _grants.PublishGrantedAsync(written.Grant, cancellationToken);
        var (_, link) = await _firstAdmins.SendAsync(written.Invitation, written.Token, tenant,
            OrganizationAddress.AcceptUrlOf(configuration.AcceptUrlTemplate, configuration.PublicUrl, tenant.Slug), cancellationToken);

        _logger.LogInformation("First-admin invitation {InvitationId} of {TenantId} created by {CallerId}", written.Invitation.Id, tenantId, _currentUser.UserId);
        return OperationResult<SentInvitationDto>.Ok(new SentInvitationDto(written.Invitation, link), statusCode: 201);
    }

    // ── Steps ─────────────────────────────────────────────────────

    /// <summary>The lock, both limits and the insert, in one transaction (design §7 step 4).</summary>
    private async Task<OperationResult<TenantDto>> AddProvisioningTenantAsync(string name, string slug, Caller caller, CancellationToken cancellationToken)
    {
        var maxOrganizations = await GetIntAsync(EnterpriseSettingKeys.MaxOrganizations, EnterpriseSettingKeys.MaxOrganizationsDefault, cancellationToken);
        var maxPerCreator = await GetIntAsync(EnterpriseSettingKeys.MaxPerCreator, EnterpriseSettingKeys.MaxPerCreatorDefault, cancellationToken);

        TenantDto? tenant = null;
        OperationResult transaction;
        try
        {
            transaction = await _unitOfWork.ExecuteInTransactionAsync(async ct =>
            {
                await _repository.LockCreationAsync(ct);

                if (await _repository.CountAsync(ct) >= maxOrganizations)
                {
                    throw new EnterpriseAbortException(OperationResult.Fail(
                        "This deployment has reached its limit of enterprise organizations.", 422, AuthErrorCodes.EnterpriseLimitReached));
                }

                if (!caller.IsSystemAdmin
                    && await _repository.CountCreatedByAsync(caller.UserId.ToString(), ct) >= maxPerCreator)
                {
                    throw new EnterpriseAbortException(OperationResult.Fail(
                        "You have reached your limit of enterprise organizations.", 422, AuthErrorCodes.EnterpriseLimitReached));
                }

                var added = await _repository.AddProvisioningAsync(name, slug, DateTime.UtcNow, ct);
                Require(added.Success ? OperationResult.Ok() : added.AsFailure());
                tenant = added.Data;
            }, cancellationToken);
        }
        catch (EnterpriseAbortException refused)
        {
            return refused.Result.AsFailure<TenantDto>();
        }

        if (!transaction.Success || tenant is null)
        {
            // A unique violation at commit is a concurrent request with the same slug
            return transaction.StatusCode == 409 || transaction.Success
                ? OperationResult<TenantDto>.Fail("An organization already uses this slug.", 409, "SLUG_COLLISION")
                : transaction.AsFailure<TenantDto>();
        }

        _logger.LogInformation("Enterprise organization {TenantId}: Provisioning, realm {RealmName}", tenant.Id, tenant.RealmName);
        return OperationResult<TenantDto>.Ok(tenant);
    }

    // ── Checks ────────────────────────────────────────────────────

    /// <summary>Signed in; a System Admin, or self-service allowed and a shared-realm account with a verified email.</summary>
    private async Task<OperationResult<Caller>> CheckCallerAsync(CancellationToken cancellationToken)
    {
        var userId = _currentUser.UserId;
        if (userId == Guid.Empty)
        {
            return OperationResult<Caller>.Unauthorized();
        }

        if (await _permissions.IsSystemAdminAsync(userId, cancellationToken))
        {
            return OperationResult<Caller>.Ok(new Caller(userId, IsSystemAdmin: true));
        }

        var creation = await GetStringAsync(EnterpriseSettingKeys.Creation, cancellationToken);
        if (!string.Equals(creation, EnterpriseSettingKeys.CreationVerifiedUsers, StringComparison.Ordinal))
        {
            return OperationResult<Caller>.Fail(
                "Only a System Admin can create an enterprise organization.", 403, AuthErrorCodes.SystemAdminRequired);
        }

        return await HasVerifiedSharedRealmEmailAsync(userId, cancellationToken)
            ? OperationResult<Caller>.Ok(new Caller(userId, IsSystemAdmin: false))
            : OperationResult<Caller>.Fail(
                "Verify your email address with the identity provider before creating an enterprise organization.",
                403, AuthErrorCodes.EmailNotVerified);
    }

    /// <summary>
    /// The caller's shared-realm account, as Keycloak reports it: a session does not store <c>email_verified</c>.
    /// An enterprise realm's account never creates organizations.
    /// </summary>
    private async Task<bool> HasVerifiedSharedRealmEmailAsync(Guid userId, CancellationToken cancellationToken)
    {
        var user = await _users.GetByIdAsync(userId, cancellationToken);
        if (user is not { Success: true, Data: { RealmName: null, ExternalUserId: { } externalUserId } account })
        {
            return false;
        }

        var found = await _identityProviderAdmin.FindUserByEmailAsync(_keycloak.CurrentValue.SharedRealmName, account.Email, cancellationToken);
        return found is { Success: true, Data: { EmailVerified: true } identity } && identity.ExternalUserId == externalUserId;
    }

    /// <summary>
    /// Who manages an organization's first-admin invitation: System Admins, and the organization's creator until a first
    /// admin has joined (GU-69 part 3, D8), so a self-service creator can resend a link they did not copy without our
    /// staff. Once a first admin has joined, the organization's own admins invite people.
    /// </summary>
    private async Task<OperationResult> RequireFirstAdminManagerAsync(Guid tenantId, CancellationToken cancellationToken)
    {
        var userId = _currentUser.UserId;
        if (userId == Guid.Empty)
        {
            return OperationResult.Unauthorized();
        }

        if (await _permissions.IsSystemAdminAsync(userId, cancellationToken))
        {
            return OperationResult.Ok();
        }

        return await _repository.IsCreatedByAsync(tenantId, userId.ToString(), cancellationToken)
            && !await _repository.HasAcceptedFirstAdminAsync(tenantId, cancellationToken)
            ? OperationResult.Ok()
            : OperationResult.Fail(
                "Only a System Admin, or the organization's creator until its first admin joins, can manage its first admin.",
                403, AuthErrorCodes.SystemAdminRequired);
    }

    /// <summary>The provisioning credential, a valid public URL on the default domain, the accept URL and the app client id.</summary>
    private async Task<OperationResult<Configuration>> CheckConfiguredAsync(CancellationToken cancellationToken)
    {
        var appClientId = _keycloak.CurrentValue.AppClientId;
        var publicUrl = OrganizationAddress.ParsePublicUrl(
            await GetStringAsync(EnterpriseSettingKeys.PublicUrl, cancellationToken),
            await GetStringAsync(DefaultDomainSettingKey, cancellationToken));
        if (!_provisioner.IsConfigured || publicUrl is null || string.IsNullOrWhiteSpace(appClientId))
        {
            return OperationResult<Configuration>.Fail(
                $"Enterprise organizations are not set up: the provisioning credential (setup wizard) and {EnterpriseSettingKeys.PublicUrl} on the default domain are needed.",
                422, AuthErrorCodes.EnterpriseNotConfigured);
        }

        var acceptUrl = await InvitationLinks.GetAcceptUrlTemplateAsync(_settings, cancellationToken);
        if (acceptUrl is null)
        {
            return OperationResult<Configuration>.Fail(
                $"Invitations cannot be sent until the {InvitationSettingKeys.AcceptUrl} setting is configured with a {InvitationSettingKeys.TokenPlaceholder} placeholder.",
                422, AuthErrorCodes.InvitationUrlNotConfigured);
        }

        return OperationResult<Configuration>.Ok(new Configuration(publicUrl, acceptUrl, appClientId));
    }

    /// <summary>A System Admin, an Active enterprise organization, and the configuration its invitations need.</summary>
    private async Task<OperationResult<(TenantDto Tenant, Configuration Configuration)>> GetInvitationContextAsync(
        Guid tenantId, CancellationToken cancellationToken)
    {
        var admin = await RequireFirstAdminManagerAsync(tenantId, cancellationToken);
        if (!admin.Success)
        {
            return admin.AsFailure<(TenantDto, Configuration)>();
        }

        var tenant = await _repository.GetAsync(tenantId, cancellationToken);
        if (!tenant.Success || tenant.Data is null)
        {
            return tenant.AsFailure<(TenantDto, Configuration)>();
        }

        if (!tenant.Data.IsActive)
        {
            return OperationResult<(TenantDto, Configuration)>.Fail("The organization is not active.", 409, ErrorCodes.Conflict);
        }

        var configuration = await CheckConfiguredAsync(cancellationToken);
        return configuration.Success
            ? OperationResult<(TenantDto, Configuration)>.Ok((tenant.Data, configuration.Data!))
            : configuration.AsFailure<(TenantDto, Configuration)>();
    }

    private async Task<string?> GetStringAsync(string key, CancellationToken cancellationToken)
    {
        var result = await _settings.GetAsync<string>(key, cancellationToken);
        return result is { Success: true } ? result.Data?.Trim() : null;
    }

    private async Task<int> GetIntAsync(string key, int fallback, CancellationToken cancellationToken)
    {
        var result = await _settings.GetAsync<int>(key, cancellationToken);
        return result is { Success: true } ? result.Data : fallback;
    }

    private static void Require(OperationResult result)
    {
        if (!result.Success)
        {
            throw new EnterpriseAbortException(result);
        }
    }

    private sealed record Caller(Guid UserId, bool IsSystemAdmin);

    private sealed record Configuration(Uri PublicUrl, string AcceptUrlTemplate, string AppClientId);

    /// <summary>
    /// The finished steps' undos, run newest first with no cancellation (an undo must finish even when the request
    /// was cancelled). A failing undo is logged with the organization and realm and left to the provisioning sweep;
    /// the next undo still runs.
    /// </summary>
    private sealed class UndoStack(ILogger logger, Guid tenantId, string realmName)
    {
        private readonly Stack<(string Name, Func<CancellationToken, Task<OperationResult>> Undo)> _steps = new();

        public void Push(string name, Func<CancellationToken, Task<OperationResult>> undo) => _steps.Push((name, undo));

        public async Task<OperationResult<T>> RunAsync<T>(OperationResult failure)
        {
            logger.LogWarning(
                "Enterprise organization {TenantId} (realm {RealmName}) could not be created: {Reason}. Undoing {Count} steps",
                tenantId, realmName, failure.Message, _steps.Count);

            while (_steps.TryPop(out var step))
            {
                try
                {
                    var result = await step.Undo(CancellationToken.None);
                    if (!result.Success)
                    {
                        logger.LogError(
                            "Enterprise organization {TenantId} (realm {RealmName}): could not {Step} ({Reason}); the provisioning sweep will",
                            tenantId, realmName, step.Name, result.Message);
                    }
                }
                catch (Exception ex)
                {
                    logger.LogError(ex,
                        "Enterprise organization {TenantId} (realm {RealmName}): could not {Step}; the provisioning sweep will",
                        tenantId, realmName, step.Name);
                }
            }

            return failure.AsFailure<T>();
        }
    }
}
