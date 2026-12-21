using GroundUp.Auth.Core;
using GroundUp.Auth.Core.Abstractions;
using GroundUp.Auth.Core.Dtos;
using GroundUp.Auth.Core.Enums;
using GroundUp.Auth.Data.Abstractions;
using GroundUp.Auth.Services.Configuration;
using GroundUp.Auth.Services.Token;
using GroundUp.Core.Abstractions;
using GroundUp.Core;
using GroundUp.Core.Results;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace GroundUp.Auth.Services.Invitations;

/// <summary>
/// Default <see cref="IInvitationAcceptanceService"/>.
/// </summary>
internal sealed class InvitationAcceptanceService : IInvitationAcceptanceService
{
    private readonly IInvitationRepository _invitationRepository;
    private readonly ITenantRepository _tenantRepository;
    private readonly IIdentityProviderAdminService _identityProviderAdmin;
    private readonly IAuthFlowService _authFlowService;
    private readonly HostResolvedTenant _hostResolvedTenant;
    private readonly IOptions<AuthOptions> _authOptions;
    private readonly IOptions<KeycloakOptions> _keycloakOptions;
    private readonly ISettingsService _settings;
    private readonly ILogger<InvitationAcceptanceService> _logger;

    public InvitationAcceptanceService(
        IInvitationRepository invitationRepository,
        ITenantRepository tenantRepository,
        IIdentityProviderAdminService identityProviderAdmin,
        IAuthFlowService authFlowService,
        HostResolvedTenant hostResolvedTenant,
        IOptions<AuthOptions> authOptions,
        IOptions<KeycloakOptions> keycloakOptions,
        ISettingsService settings,
        ILogger<InvitationAcceptanceService> logger)
    {
        _invitationRepository = invitationRepository;
        _tenantRepository = tenantRepository;
        _identityProviderAdmin = identityProviderAdmin;
        _authFlowService = authFlowService;
        _hostResolvedTenant = hostResolvedTenant;
        _authOptions = authOptions;
        _keycloakOptions = keycloakOptions;
        _settings = settings;
        _logger = logger;
    }

    /// <inheritdoc />
    public async Task<OperationResult<InvitationLookupDto>> LookupAsync(string token, CancellationToken cancellationToken = default)
    {
        var invitation = await FindAsync(token, cancellationToken);
        if (invitation is null)
        {
            return OperationResult<InvitationLookupDto>.Ok(new InvitationLookupDto(false, "not_found", null, null));
        }

        if (ReasonUnusable(invitation) is { } reason)
        {
            return OperationResult<InvitationLookupDto>.Ok(new InvitationLookupDto(false, reason, null, null));
        }

        var tenant = await GetTenantAsync(invitation.TenantId, cancellationToken);
        var origin = tenant is { RealmName.Length: > 0 } enterprise ? await OriginOfAsync(enterprise, cancellationToken) : null;
        return OperationResult<InvitationLookupDto>.Ok(new InvitationLookupDto(true, null, tenant?.Name, invitation.RoleName, origin));
    }

    /// <inheritdoc />
    public async Task<OperationResult<FlowInitiationResult>> StartAsync(
        string token, bool forceLogin, string? returnUrl, HttpContext httpContext, CancellationToken cancellationToken = default)
    {
        var invitation = await FindAsync(token, cancellationToken);
        if (invitation is null)
        {
            return OperationResult<FlowInitiationResult>.NotFound("Invitation not found.");
        }

        if (ReasonUnusable(invitation) is { } reason)
        {
            return reason == "accepted"
                ? OperationResult<FlowInitiationResult>.Fail("This invitation has already been used.", 410, AuthErrorCodes.InvitationAlreadyUsed)
                : OperationResult<FlowInitiationResult>.Fail("This invitation is no longer valid.", 410, AuthErrorCodes.InvitationNoLongerValid);
        }

        var tenant = await GetTenantAsync(invitation.TenantId, cancellationToken);
        if (tenant is null || !tenant.IsActive)
        {
            return OperationResult<FlowInitiationResult>.Fail("This invitation is no longer valid.", 410, AuthErrorCodes.InvitationNoLongerValid);
        }

        // On a host that names a tenant, only that tenant's invitations (Requirement 7.2). An enterprise organization's
        // invitation only on its own host, which signs in through its realm (GU-69 part 2): never on the shared host
        var enterprise = !string.IsNullOrEmpty(tenant.RealmName);
        if ((_hostResolvedTenant.Tenant is { } hostTenant && hostTenant.Id != invitation.TenantId)
            || (enterprise && _hostResolvedTenant.Tenant is null))
        {
            return OperationResult<FlowInitiationResult>.Fail(
                "This invitation is for a different organization.", 403, AuthErrorCodes.InvitationWrongOrganization);
        }

        var page = await ChoosePageAsync(invitation, forceLogin, httpContext, tenant, cancellationToken);

        return await _authFlowService.InitiateFlowAsync(
            new FlowInitiationRequest(
                FlowType.Invitation,
                ReturnUrl: returnUrl,
                ForceLogin: page == Page.ForcedSignIn,
                InvitationId: invitation.Id,
                LoginHint: invitation.Email,
                Register: page == Page.Registration),
            httpContext,
            cancellationToken);
    }

    private enum Page { SignIn, Registration, ForcedSignIn }

    /// <summary>
    /// The identity provider page for the invitee (Requirement 7.2). A session for another email gets
    /// a forced sign-in, so the existing single sign-on session cannot sign in the wrong account. A
    /// session for the invited email gets no prompt (Keycloak returns straight away). Otherwise the
    /// account look-up picks sign-in or registration; a failed look-up falls back to sign-in, which
    /// links to registration. An enterprise organization's realm registers only its first admin, while registration is
    /// open (GU-69 part 2): everyone else gets the sign-in page, their account coming from the company's provider.
    /// </summary>
    private async Task<Page> ChoosePageAsync(
        InvitationDto invitation, bool forceLogin, HttpContext httpContext, TenantDto tenant, CancellationToken cancellationToken)
    {
        var invitedEmail = invitation.Email;
        if (forceLogin)
        {
            return Page.ForcedSignIn;
        }

        var mayRegister = string.IsNullOrEmpty(tenant.RealmName)
            || (invitation.Kind == InvitationKind.FirstAdmin && tenant.RegistrationClosedAt is null);

        var sessionEmail = httpContext.User.Identity?.IsAuthenticated == true
            ? httpContext.User.FindFirst(_authOptions.Value.EmailClaimType)?.Value ?? httpContext.User.FindFirst("email")?.Value
            : null;
        if (!string.IsNullOrEmpty(sessionEmail))
        {
            return string.Equals(sessionEmail, invitedEmail, StringComparison.OrdinalIgnoreCase) ? Page.SignIn : Page.ForcedSignIn;
        }

        if (!mayRegister)
        {
            return Page.SignIn;
        }

        // An enterprise realm open for its first admin: registration, with no look-up. The shared realm's admin client
        // may not read an enterprise realm (Keycloak answers 403), and the realm has no accounts before its first admin
        // registers; if an earlier invitee registered before a revoke, Keycloak's form says the email exists and links
        // to the sign-in page (found walking TESTING.md Part 16, GU-69 part 3)
        if (!string.IsNullOrEmpty(tenant.RealmName))
        {
            return Page.Registration;
        }

        var realm = _keycloakOptions.Value.SharedRealmName;
        try
        {
            var account = await _identityProviderAdmin.FindUserByEmailAsync(realm, invitedEmail, cancellationToken);
            if (!account.Success)
            {
                _logger.LogWarning("Invitation start: account look-up failed ({Status}); showing the sign-in page", account.StatusCode);
                return Page.SignIn;
            }

            return account.Data is null ? Page.Registration : Page.SignIn;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "Invitation start: account look-up failed; showing the sign-in page");
            return Page.SignIn;
        }
    }

    private async Task<InvitationDto?> FindAsync(string token, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(token) || token.Length > 128)
        {
            return null;
        }

        var result = await _invitationRepository.GetByTokenHashAsync(OpaqueToken.Hash(token.Trim()), cancellationToken);
        return result.Success ? result.Data : null;
    }

    private static string? ReasonUnusable(InvitationDto invitation) => invitation.Status switch
    {
        InvitationStatus.Pending => null,
        InvitationStatus.Revoked => "revoked",
        InvitationStatus.Expired => "expired",
        _ => "accepted"
    };

    /// <summary>An enterprise organization's own address, from <c>auth.application.public-url</c>; null when it is not set.</summary>
    private async Task<string?> OriginOfAsync(TenantDto tenant, CancellationToken cancellationToken)
    {
        var publicUrl = Enterprise.OrganizationAddress.ParsePublicUrl(
            (await _settings.GetAsync<string>(EnterpriseSettingKeys.PublicUrl, cancellationToken))?.Data,
            (await _settings.GetAsync<string>("auth.application.default-domain", cancellationToken))?.Data);
        return publicUrl is null ? null : Enterprise.OrganizationAddress.OriginOf(publicUrl, tenant.Slug);
    }

    private async Task<TenantDto?> GetTenantAsync(Guid tenantId, CancellationToken cancellationToken)
    {
        var tenants = await _tenantRepository.GetByIdsBypassFilterAsync([tenantId], cancellationToken);
        return tenants.Success ? tenants.Data?.FirstOrDefault() : null;
    }
}
