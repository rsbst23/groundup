using System.Security.Claims;
using GroundUp.Auth.Core;
using GroundUp.Auth.Core.Dtos;
using GroundUp.Auth.Core.Enums;
using GroundUp.Auth.Data.Abstractions;
using GroundUp.Auth.Services.Events;
using GroundUp.Auth.Services.Identity;
using GroundUp.Auth.Services.Membership;
using GroundUp.Auth.Services.Roles;
using GroundUp.Auth.Services.Session;
using GroundUp.Core;
using GroundUp.Core.Abstractions;
using GroundUp.Core.Results;
using GroundUp.Data.Abstractions;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace GroundUp.Auth.Services.Invitations;

/// <summary>
/// Handles the <see cref="FlowType.Invitation"/> callback (GU-68 Requirement 7.3-7.6): checks the
/// invitation again (it may have changed during sign-in), matches the signed-in email, claims or
/// merges the pending user, re-checks that the creator may still grant the role, then activates the
/// membership and signs the user in to the invitation's tenant. A refusal leaves the invitation as
/// it was, so the invitee can start again from the link.
/// </summary>
internal sealed class InvitationFlowHandler : IFlowHandler
{
    private const string EmailVerifiedAttribute = "email_verified";

    private readonly IIdentityProviderService _identityProviderService;
    private readonly IIdTokenValidator _idTokenValidator;
    private readonly CallbackSessionGuard _sessionGuard;
    private readonly IAuthFlowStateService _authFlowStateService;
    private readonly IInvitationRepository _invitationRepository;
    private readonly SignInUserResolver _userResolver;
    private readonly InvitationAcceptor _acceptor;
    private readonly ISettingsService _settingsService;
    private readonly ITokenService _tokenService;
    private readonly IAuthCookieWriter _authCookieWriter;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly TenantContext _tenantContext;
    private readonly ILogger<InvitationFlowHandler> _logger;

    public InvitationFlowHandler(
        IIdentityProviderService identityProviderService,
        IIdTokenValidator idTokenValidator,
        CallbackSessionGuard sessionGuard,
        IAuthFlowStateService authFlowStateService,
        IInvitationRepository invitationRepository,
        SignInUserResolver userResolver,
        InvitationAcceptor acceptor,
        ISettingsService settingsService,
        ITokenService tokenService,
        IAuthCookieWriter authCookieWriter,
        IHttpContextAccessor httpContextAccessor,
        TenantContext tenantContext,
        ILogger<InvitationFlowHandler> logger)
    {
        _identityProviderService = identityProviderService;
        _idTokenValidator = idTokenValidator;
        _sessionGuard = sessionGuard;
        _authFlowStateService = authFlowStateService;
        _invitationRepository = invitationRepository;
        _userResolver = userResolver;
        _acceptor = acceptor;
        _settingsService = settingsService;
        _tokenService = tokenService;
        _authCookieWriter = authCookieWriter;
        _httpContextAccessor = httpContextAccessor;
        _tenantContext = tenantContext;
        _logger = logger;
    }

    /// <inheritdoc />
    public FlowType HandledFlowType => FlowType.Invitation;

    /// <inheritdoc />
    public async Task<FlowResult> HandleCallbackAsync(FlowCallbackContext context)
    {
        var state = context.ConsumedState;

        // 1. Identity provider: code exchange, ID token, session age, user info
        var tokenResponse = await _identityProviderService.ExchangeCodeForTokensAsync(
            context.AuthorizationCode, context.RedirectUri, state.Realm, codeVerifier: context.CodeVerifier);
        if (tokenResponse is null)
        {
            return await FailAsync(state.Id, "CODE_EXCHANGE_FAILED", "Failed to exchange authorization code for tokens.", 400);
        }

        var idToken = await _idTokenValidator.ValidateAsync(tokenResponse.IdToken, state.Nonce, state.Realm);
        if (!idToken.Success || idToken.Data is null)
        {
            return await FailAsync(state.Id, idToken.ErrorCode ?? IdTokenErrorCodes.Invalid, idToken.Message, 400);
        }

        var authTime = _sessionGuard.ResolveAuthTime(idToken.Data);
        if (await _sessionGuard.CheckAsync(authTime, tenantId: null) is { } systemCapReached)
        {
            return systemCapReached;
        }

        var userInfo = await _identityProviderService.GetUserInfoAsync(tokenResponse.AccessToken, state.Realm);
        if (userInfo is null)
        {
            return await FailAsync(state.Id, "USERINFO_FAILED", "Failed to retrieve user information from identity provider.", 400);
        }

        // 2. The invitation, checked again
        var invitation = state.InvitationId is { } invitationId
            ? (await _invitationRepository.GetByIdAnyTenantAsync(invitationId)).Data
            : null;
        if (invitation is null || invitation.Status is InvitationStatus.Revoked or InvitationStatus.Expired)
        {
            return await FailAsync(state.Id, AuthErrorCodes.InvitationNoLongerValid, "This invitation is no longer valid.", 410);
        }

        if (invitation.Status == InvitationStatus.Accepted)
        {
            return await FailAsync(state.Id, AuthErrorCodes.InvitationAlreadyUsed, "This invitation has already been used.", 410);
        }

        // GU-69 part 2: the sign-in went through the host's realm (the shared realm off enterprise hosts), and an
        // enterprise organization's host accepts only its own invitations
        var hostRealm = context.HostResolvedTenant?.RealmName;
        if (!string.Equals(state.Realm, hostRealm, StringComparison.Ordinal)
            || (hostRealm is not null && context.HostResolvedTenant!.Id != invitation.TenantId))
        {
            _logger.LogWarning("Invitation {InvitationId} refused: the sign-in did not go through its organization's realm", invitation.Id);
            return await FailAsync(state.Id, AuthErrorCodes.WrongRealm, "This sign-in is for another organization. Please open the invitation link again.", 400);
        }

        // 3. The signed-in email must be the invited one; the link counts as proof of it unless the
        //    application requires the identity provider's verification as well
        if (!string.Equals(userInfo.Email?.Trim(), invitation.Email.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            return await FailAsync(state.Id, AuthErrorCodes.InvitationEmailMismatch,
                $"This invitation was sent to {invitation.Email}. Sign in with that email address to accept it.", 403);
        }

        if (await RequiresVerifiedEmailAsync() && !IsEmailVerified(userInfo))
        {
            return await FailAsync(state.Id, AuthErrorCodes.EmailNotVerified,
                "Verify your email address with the identity provider, then open the invitation link again.", 403);
        }

        // 4. Act in the invitation's tenant from here on (role checks, token)
        var tenantId = invitation.TenantId;
        _tenantContext.TenantId = tenantId;

        // 5. Claim the pending user, or merge it into the signed-in existing user
        var user = await _userResolver.ResolveAsync(userInfo, state.Realm, invitation.UserId);

        // 6-10. Accept (an Active member only closes the invitation), the tenant's session lifetime checked before
        //       anything changes; then sign in
        var acceptance = await _acceptor.AcceptAsync(
            invitation, user.Id, () => _sessionGuard.CheckAsync(authTime, tenantId));
        if (acceptance.Refusal is { } refusal)
        {
            if (refusal.ErrorCode is { } code)
            {
                await _authFlowStateService.MarkFailedAsync(state.Id, code);
            }

            return refusal;
        }

        return await SignInAsync(state.Id, user.Id, tenantId, authTime, tokenResponse.IdToken, acceptance.AlreadyMember);
    }

    private async Task<FlowResult> SignInAsync(
        Guid stateId, Guid userId, Guid tenantId, DateTimeOffset authTime, string? idToken, bool alreadyMember)
    {
        var authTimeClaim = new Claim("auth_time", authTime.ToUnixTimeSeconds().ToString(), ClaimValueTypes.Integer64);
        var token = await _tokenService.GenerateTokenAsync(userId, tenantId, new[] { authTimeClaim });
        if (token is null)
        {
            return await FailAsync(stateId, "TOKEN_GENERATION_FAILED", "Failed to generate authentication token.", 400);
        }

        var httpContext = _httpContextAccessor.HttpContext;
        if (httpContext is not null)
        {
            await _authCookieWriter.WriteAuthCookieAsync(httpContext, token);
            if (!string.IsNullOrWhiteSpace(idToken))
            {
                await _authCookieWriter.WriteIdTokenCookieAsync(httpContext, idToken);
            }
        }

        return FlowResult.Success(token, alreadyMember: alreadyMember);
    }

    private async Task<FlowResult> FailAsync(Guid stateId, string errorCode, string message, int status)
    {
        await _authFlowStateService.MarkFailedAsync(stateId, errorCode);
        return FlowResult.Error(errorCode, message, status);
    }

    private async Task<bool> RequiresVerifiedEmailAsync()
    {
        try
        {
            var result = await _settingsService.GetAsync<bool>(InvitationSettingKeys.RequireVerifiedEmail);
            return result is { Success: true, Data: true };
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Fail closed: when the rule cannot be read, require verification
            _logger.LogWarning(ex, "The {Setting} setting could not be read; requiring a verified email", InvitationSettingKeys.RequireVerifiedEmail);
            return true;
        }
    }

    private static bool IsEmailVerified(ExternalUserInfo userInfo)
        => userInfo.Attributes is not null
           && userInfo.Attributes.TryGetValue(EmailVerifiedAttribute, out var value)
           && string.Equals(value, "true", StringComparison.OrdinalIgnoreCase);

}
