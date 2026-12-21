using GroundUp.Auth.Core;
using GroundUp.Auth.Core.Dtos;
using GroundUp.Auth.Core.Enums;
using GroundUp.Auth.Data.Abstractions;
using GroundUp.Auth.Services.Configuration;
using GroundUp.Auth.Services.Session;
using GroundUp.Core.Results;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace GroundUp.Auth.Services;

/// <summary>
/// Orchestrator service for authentication flows. Creates <c>AuthFlowState</c> rows
/// at initiation and dispatches OAuth callbacks to the matching <see cref="IFlowHandler"/>
/// based on the stored <c>FlowType</c>.
/// </summary>
public sealed class AuthFlowService : IAuthFlowService
{
    private readonly IAuthUrlBuilder _authUrlBuilder;
    private readonly IAuthFlowStateService _authFlowStateService;
    private readonly IAuthFlowStateRepository _authFlowStateRepository;
    private readonly IEnumerable<IFlowHandler> _flowHandlers;
    private readonly HostResolvedTenant _hostResolvedTenant;
    private readonly IOptions<AuthOptions> _authOptions;
    private readonly ISessionPolicyProvider _sessionPolicyProvider;
    private readonly ILogger<AuthFlowService> _logger;

    /// <summary>
    /// Initializes a new instance of <see cref="AuthFlowService"/>.
    /// </summary>
    /// <param name="authUrlBuilder">Builds Keycloak authorization URLs with security parameters.</param>
    /// <param name="authFlowStateService">Manages AuthFlowState lifecycle (initiate, consume, mark failed).</param>
    /// <param name="authFlowStateRepository">Repository for AuthFlowState lookup by state token.</param>
    /// <param name="flowHandlers">All registered flow handler implementations.</param>
    /// <param name="hostResolvedTenant">The host-resolved tenant for the current request.</param>
    /// <param name="authOptions">Authentication configuration options.</param>
    /// <param name="sessionPolicyProvider">Supplies the absolute session lifetime sent as <c>max_age</c>.</param>
    /// <param name="logger">Logger instance.</param>
    public AuthFlowService(
        IAuthUrlBuilder authUrlBuilder,
        IAuthFlowStateService authFlowStateService,
        IAuthFlowStateRepository authFlowStateRepository,
        IEnumerable<IFlowHandler> flowHandlers,
        HostResolvedTenant hostResolvedTenant,
        IOptions<AuthOptions> authOptions,
        ISessionPolicyProvider sessionPolicyProvider,
        ILogger<AuthFlowService> logger)
    {
        _authUrlBuilder = authUrlBuilder;
        _authFlowStateService = authFlowStateService;
        _authFlowStateRepository = authFlowStateRepository;
        _flowHandlers = flowHandlers;
        _hostResolvedTenant = hostResolvedTenant;
        _authOptions = authOptions;
        _sessionPolicyProvider = sessionPolicyProvider;
        _logger = logger;
    }

    /// <inheritdoc />
    public async Task<OperationResult<FlowInitiationResult>> InitiateFlowAsync(
        FlowInitiationRequest request,
        HttpContext httpContext,
        CancellationToken cancellationToken = default)
    {
        var options = _authOptions.Value;

        // The return URL must be a path on this site, checked before anything is created (no open redirect)
        if (!ReturnUrlRules.TryNormalize(request.ReturnUrl, options.CallbackPath, out var returnUrl))
        {
            _logger.LogInformation("Auth flow refused: the return URL is not a path on this site");
            return OperationResult<FlowInitiationResult>.Fail(
                "The return URL must be a path on this site.", 400, AuthErrorCodes.InvalidReturnUrl);
        }

        // GU-69 part 2: an enterprise organization's host offers its own sign-in and invitations only. The System
        // sign-in (shared realm), creating an organization and join links are not there: an unknown route
        if (!string.IsNullOrEmpty(_hostResolvedTenant.Tenant?.RealmName)
            && request.FlowType is not (FlowType.Login or FlowType.Invitation))
        {
            _logger.LogInformation(
                "Auth flow refused: {FlowType} is not available on enterprise tenant {TenantId}'s host",
                request.FlowType, _hostResolvedTenant.Tenant.Id);
            return OperationResult<FlowInitiationResult>.NotFound("Not found.");
        }

        // GU-117: a System Admin's sign-in ignores the host's organization: the shared realm, System's lifetime
        var tenant = request.FlowType == FlowType.SystemLogin ? null : _hostResolvedTenant.Tenant;

        // Determine realm override for enterprise tenants
        var realmOverride = tenant?.RealmName;

        // Build the absolute redirect URI from the request scheme/host + configured callback path
        var redirectUri = $"{httpContext.Request.Scheme}://{httpContext.Request.Host}{options.CallbackPath}";

        // Build the authorization URL (generates state, nonce, PKCE)
        // Sign-up flows get prompt=create so users land on Keycloak's registration form
        var isSignup = request.FlowType == FlowType.NewOrganization || request.FlowType == FlowType.SimpleSignup || request.Register;

        // max_age is the absolute session lifetime: of the host-pinned tenant when the host names
        // one (tenant values can only be shorter), otherwise the System value.
        var policy = tenant is not null
            ? await _sessionPolicyProvider.GetPolicyForTenantAsync(tenant.Id, cancellationToken)
            : await _sessionPolicyProvider.GetSystemPolicyAsync(cancellationToken);

        // GU-69 part 2: on an enterprise host, straight to the company's sign-in when one is named; not for a
        // registration (the first admin's password account) or when the person asked for the password sign-in
        var identityProviderHint = tenant is { RealmName: not null, IdentityProviderAlias: { Length: > 0 } alias }
                                   && !isSignup && !request.PasswordSignIn
            ? alias
            : null;

        var urlRequest = new AuthUrlRequest(
            realmOverride,
            redirectUri,
            IsSignup: isSignup,
            MaxAgeSeconds: (int)policy.AbsoluteLifetime.TotalSeconds,
            ForceLogin: request.ForceLogin,
            LoginHint: request.LoginHint,
            IdentityProviderHint: identityProviderHint);
        var urlResult = await _authUrlBuilder.BuildAuthorizationUrlAsync(urlRequest, cancellationToken);

        if (!urlResult.Success)
        {
            return urlResult.AsFailure<FlowInitiationResult>();
        }

        var authUrl = urlResult.Data!;

        // Extract client IP and user agent from HttpContext
        var clientIp = httpContext.Connection.RemoteIpAddress?.ToString();
        var userAgent = httpContext.Request.Headers["User-Agent"].ToString();
        if (string.IsNullOrEmpty(userAgent))
        {
            userAgent = null;
        }

        // Create the AuthFlowState via the service
        var initiateRequest = new InitiateAuthFlowRequest(
            FlowType: request.FlowType,
            TenantId: tenant?.Id,
            InvitationId: request.InvitationId,
            JoinLinkId: request.JoinLinkId,
            Realm: realmOverride,
            ReturnUrl: returnUrl,
            StateToken: authUrl.StateToken,
            CodeVerifier: authUrl.CodeVerifier,
            RedirectUri: authUrl.RedirectUri,
            OrganizationName: request.FlowType == FlowType.NewOrganization ? request.OrganizationName : null,
            Nonce: authUrl.Nonce,
            CreatedByIp: clientIp,
            CreatedByUserAgent: userAgent,
            Lifetime: TimeSpan.FromMinutes(options.FlowStateExpirationMinutes));

        var stateResult = await _authFlowStateService.InitiateAsync(initiateRequest, cancellationToken);

        if (!stateResult.Success)
        {
            return stateResult.AsFailure<FlowInitiationResult>();
        }

        var flowState = stateResult.Data!;

        // Set the state cookie for browser-binding CSRF protection
        SetStateCookie(httpContext, authUrl.StateToken, options);

        _logger.LogDebug(
            "Auth flow initiated: FlowType={FlowType}, StateId={FlowStateId}",
            request.FlowType,
            flowState.Id);

        return OperationResult<FlowInitiationResult>.Ok(
            new FlowInitiationResult(authUrl.AuthorizationUrl, flowState.Id));
    }

    /// <inheritdoc />
    public async Task<OperationResult<FlowResult>> HandleCallbackAsync(
        string code,
        string state,
        HttpContext httpContext,
        CancellationToken cancellationToken = default)
    {
        var options = _authOptions.Value;

        // 1. Read and validate the state cookie binding (CSRF protection). The sign-in is refused;
        //    the state is only read (not changed) to find where the client asked to return to.
        var stateCookie = httpContext.Request.Cookies[options.StateCookieName];

        if (string.IsNullOrEmpty(stateCookie))
        {
            _logger.LogWarning("Callback rejected: state cookie '{CookieName}' is missing", options.StateCookieName);
            return Result(
                FlowResult.Error("CSRF_STATE_MISMATCH", "State cookie is missing — possible CSRF or session expired.", 403),
                await FindReturnUrlAsync(state, cancellationToken));
        }

        if (!string.Equals(state, stateCookie, StringComparison.Ordinal))
        {
            _logger.LogWarning("Callback rejected: state parameter does not match state cookie");
            return Result(
                FlowResult.Error("CSRF_STATE_MISMATCH", "State parameter does not match state cookie — possible CSRF.", 403),
                await FindReturnUrlAsync(state, cancellationToken));
        }

        // 2. Look up the AuthFlowState by StateToken
        var flowState = await FindStateAsync(state, cancellationToken);

        if (flowState is null)
        {
            _logger.LogWarning("Callback rejected: no AuthFlowState found for state token");
            return OperationResult<FlowResult>.Ok(
                FlowResult.Error("STATE_NOT_FOUND", "No matching flow state found.", 404));
        }

        // 3. Check if already consumed (replay attack)
        if (flowState.Status == FlowStatus.Consumed)
        {
            _logger.LogWarning(
                "Callback rejected: AuthFlowState '{FlowStateId}' already consumed (replay attack)",
                flowState.Id);
            return Result(
                FlowResult.Error("FLOW_ALREADY_CONSUMED", "This flow has already been processed.", 410),
                flowState.ReturnUrl);
        }

        // 4. Check if expired
        if (flowState.Status == FlowStatus.Expired || flowState.ExpiresAt <= DateTime.UtcNow)
        {
            _logger.LogWarning(
                "Callback rejected: AuthFlowState '{FlowStateId}' has expired",
                flowState.Id);
            return Result(
                FlowResult.Error("FLOW_EXPIRED", "The authentication flow has expired. Please try again.", 400),
                flowState.ReturnUrl);
        }

        // 5. Check if already failed
        if (flowState.Status == FlowStatus.Failed)
        {
            _logger.LogWarning(
                "Callback rejected: AuthFlowState '{FlowStateId}' is in failed state",
                flowState.Id);
            return Result(
                FlowResult.Error("FLOW_FAILED", "This flow has already failed.", 400),
                flowState.ReturnUrl);
        }

        // 6. Consume the state (transition Pending → Consumed)
        var consumeResult = await _authFlowStateService.ConsumeAsync(
            flowState.Id, flowState.FlowType, cancellationToken);

        if (!consumeResult.Success)
        {
            // Could be a race condition where another request consumed it first
            if (consumeResult.StatusCode == 409)
            {
                return Result(
                    FlowResult.Error("FLOW_ALREADY_CONSUMED", "This flow has already been processed.", 410),
                    flowState.ReturnUrl);
            }

            _logger.LogWarning(
                "Callback rejected: failed to consume AuthFlowState '{FlowStateId}': {Message}",
                flowState.Id,
                consumeResult.Message);
            return Result(
                FlowResult.Error("CONSUME_FAILED", consumeResult.Message, consumeResult.StatusCode),
                flowState.ReturnUrl);
        }

        var consumedState = consumeResult.Data!;

        // 7. Clear the state cookie (single-use)
        ClearStateCookie(httpContext, options);

        // 8. Resolve the correct flow handler
        var handler = _flowHandlers.FirstOrDefault(
            h => h.HandledFlowType == consumedState.FlowType);

        if (handler is null)
        {
            _logger.LogError(
                "No flow handler registered for FlowType '{FlowType}'",
                consumedState.FlowType);

            // Mark the flow as failed since no handler can process it
            await _authFlowStateService.MarkFailedAsync(
                consumedState.Id,
                $"No handler registered for FlowType '{consumedState.FlowType}'",
                cancellationToken);

            return Result(
                FlowResult.Error("NO_HANDLER", $"No handler registered for flow type '{consumedState.FlowType}'.", 500),
                consumedState.ReturnUrl);
        }

        // 9. Build callback context and invoke the handler
        var callbackContext = new FlowCallbackContext(
            AuthorizationCode: code,
            CodeVerifier: consumedState.CodeVerifier,
            RedirectUri: consumedState.RedirectUri,
            ConsumedState: consumedState,
            HostResolvedTenant: _hostResolvedTenant.Tenant);

        _logger.LogDebug(
            "Dispatching callback to handler for FlowType={FlowType}, StateId={FlowStateId}",
            consumedState.FlowType,
            consumedState.Id);

        var flowResult = await handler.HandleCallbackAsync(callbackContext);

        // The return URL comes from the flow state only, so a handler cannot send the browser elsewhere
        return Result(flowResult, consumedState.ReturnUrl);
    }

    /// <inheritdoc />
    public async Task<OperationResult<FlowResult>> HandleProviderErrorAsync(
        string state,
        string error,
        string? errorDescription,
        HttpContext httpContext,
        CancellationToken cancellationToken = default)
    {
        var options = _authOptions.Value;
        var providerError = IdpErrorPattern.IsMatch(error) ? error : null;
        var flowState = await FindStateAsync(state, cancellationToken);

        _logger.LogInformation(
            "Identity provider reported {ProviderError} for AuthFlowState {FlowStateId}: {Description}",
            providerError ?? "an unrecognised error",
            flowState?.Id,
            Truncate(errorDescription, 200));

        if (flowState is null)
        {
            return OperationResult<FlowResult>.Ok(IdpErrorResult(providerError));
        }

        // Only the browser that started the flow may end it: without the matching state cookie the
        // state is left alone, so someone holding a state token cannot fail another person's sign-in.
        var stateCookie = httpContext.Request.Cookies[options.StateCookieName];
        if (string.Equals(state, stateCookie, StringComparison.Ordinal) && flowState.Status == FlowStatus.Pending)
        {
            await _authFlowStateService.MarkFailedAsync(
                flowState.Id, $"Identity provider error: {providerError ?? "unrecognised"}", cancellationToken);
            ClearStateCookie(httpContext, options);
        }

        return Result(IdpErrorResult(providerError), flowState.ReturnUrl);
    }

    private static readonly System.Text.RegularExpressions.Regex IdpErrorPattern =
        new("^[a-z_]{1,64}$", System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    private static FlowResult IdpErrorResult(string? providerError) =>
        FlowResult.Error(AuthErrorCodes.IdpError, "The identity provider reported an error.", 400) with { IdpError = providerError };

    private static OperationResult<FlowResult> Result(FlowResult flowResult, string? returnUrl) =>
        OperationResult<FlowResult>.Ok(flowResult with { ReturnUrl = returnUrl });

    /// <summary>The flow state for a state token, or null when there is none.</summary>
    private async Task<AuthFlowStateDto?> FindStateAsync(string state, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(state))
        {
            return null;
        }

        var lookup = await _authFlowStateRepository.FindByStateTokenAsync(state, cancellationToken);
        return lookup is { Success: true, Data: not null } ? lookup.Data : null;
    }

    /// <summary>A read-only lookup of the return URL for a state token (used when the flow is refused).</summary>
    private async Task<string?> FindReturnUrlAsync(string state, CancellationToken cancellationToken) =>
        (await FindStateAsync(state, cancellationToken))?.ReturnUrl;

    private static string? Truncate(string? value, int maxLength) =>
        value is null || value.Length <= maxLength ? value : value[..maxLength];

    /// <summary>
    /// Sets the state cookie for browser-binding CSRF protection.
    /// Short-lived, HttpOnly, Secure (per <c>AuthOptions.CookieSecure</c>), SameSite=Lax, Path="/".
    /// Lax, not Strict, because the cookie must be sent when the identity provider redirects the
    /// browser back to the callback from another site.
    /// </summary>
    private static void SetStateCookie(HttpContext httpContext, string stateToken, AuthOptions options)
    {
        var cookieOptions = new CookieOptions
        {
            HttpOnly = true,
            // Follows the same setting as the auth cookie. A hard-coded true made the cookie
            // vanish on plain-http hosts other than localhost (browsers refuse Secure cookies
            // there), so every callback failed with CSRF_STATE_MISMATCH.
            Secure = options.CookieSecure,
            SameSite = SameSiteMode.Lax,
            Path = "/",
            // State cookie lives as long as the flow state
            Expires = DateTimeOffset.UtcNow.AddMinutes(options.FlowStateExpirationMinutes)
        };

        httpContext.Response.Cookies.Append(options.StateCookieName, stateToken, cookieOptions);
    }

    /// <summary>
    /// Clears the state cookie after successful consumption.
    /// </summary>
    private static void ClearStateCookie(HttpContext httpContext, AuthOptions options)
    {
        httpContext.Response.Cookies.Delete(options.StateCookieName, new CookieOptions
        {
            HttpOnly = true,
            Secure = options.CookieSecure,
            SameSite = SameSiteMode.Lax,
            Path = "/"
        });
    }
}
