using Microsoft.AspNetCore.Http;

namespace GroundUp.Auth.Services.Configuration;

/// <summary>
/// Configuration options for the GroundUp auth service layer.
/// Bound from the "GroundUp:Auth" configuration section.
/// </summary>
public sealed class AuthOptions
{
    /// <summary>
    /// Cache TTL for resolved permission sets, in minutes. Default: 15.
    /// </summary>
    public int PermissionCacheTtlMinutes { get; set; } = 15;

    /// <summary>
    /// JWT claim type used to extract the user identifier. Default: "sub".
    /// </summary>
    public string UserIdClaimType { get; set; } = "sub";

    /// <summary>
    /// JWT claim type used to extract the user's email address. Default: "email".
    /// </summary>
    public string EmailClaimType { get; set; } = "email";

    /// <summary>
    /// JWT claim type used to extract the user's display name. Default: "name".
    /// </summary>
    public string DisplayNameClaimType { get; set; } = "name";

    /// <summary>
    /// JWT claim type used to extract the tenant identifier. Default: "tid".
    /// </summary>
    public string TenantIdClaimType { get; set; } = "tid";

    /// <summary>
    /// The signing key used for JWT token generation and validation.
    /// Used as the default/fallback key when no per-tenant key is configured.
    /// </summary>
    public string JwtSigningKey { get; set; } = string.Empty;

    /// <summary>
    /// The issuer claim value for generated JWT tokens. Default: "GroundUp".
    /// </summary>
    public string Issuer { get; set; } = "GroundUp";

    /// <summary>
    /// The audience claim value for generated JWT tokens. Default: "GroundUp".
    /// </summary>
    public string Audience { get; set; } = "GroundUp";

    /// <summary>
    /// Token expiration time in minutes. Default: 15. Only the fallback when the runtime setting
    /// <c>auth.session.token-lifetime-minutes</c> cannot be read. Kept short because a token whose access
    /// was revoked is honored by other instances until it expires (see <c>ITokenRevocationStore</c>).
    /// </summary>
    public int TokenExpirationMinutes { get; set; } = 15;

    /// <summary>
    /// The name of the authentication cookie. Default: "AuthToken".
    /// </summary>
    public string CookieName { get; set; } = "AuthToken";

    /// <summary>
    /// The name of the cookie used to store the Keycloak id_token for RP-initiated logout.
    /// Default: "IdToken".
    /// </summary>
    public string IdTokenCookieName { get; set; } = "IdToken";

    /// <summary>
    /// The name of the authentication cookie on an enterprise organization's host (GU-69 part 2): host-only, and
    /// prefixed with <c>__Host-</c> when <see cref="CookieSecure"/> is true (<see cref="AuthCookieNaming"/>).
    /// Must differ from <see cref="CookieName"/>. Default: "OrgAuthToken".
    /// </summary>
    public string EnterpriseCookieName { get; set; } = "OrgAuthToken";

    /// <summary>
    /// The name of the id_token cookie on an enterprise organization's host (GU-69 part 2), like
    /// <see cref="EnterpriseCookieName"/>. Must differ from <see cref="IdTokenCookieName"/>. Default: "OrgIdToken".
    /// </summary>
    public string EnterpriseIdTokenCookieName { get; set; } = "OrgIdToken";

    /// <summary>
    /// Whether the authentication cookie requires HTTPS. Default: true.
    /// </summary>
    public bool CookieSecure { get; set; } = true;

    /// <summary>
    /// The SameSite mode for the authentication cookie. Default: Strict.
    /// </summary>
    public SameSiteMode CookieSameSite { get; set; } = SameSiteMode.Strict;

    /// <summary>
    /// Absolute session lifetime cap in minutes, measured from auth_time.
    /// Sliding refresh stops after this threshold. Default: 480 (8 hours).
    /// Must be greater than 0 and >= TokenExpirationMinutes.
    /// </summary>
    public int AbsoluteSessionLifetimeMinutes { get; set; } = 480;

    /// <summary>
    /// How long a sign-in can take, in minutes: the lifetime of the AuthFlowState and of the
    /// state cookie. Default: 30, Keycloak's default Login timeout, so a person who verifies their
    /// email while Keycloak still holds the registration can still finish the sign-up (GU-75).
    /// </summary>
    public int FlowStateExpirationMinutes { get; set; } = 30;

    /// <summary>
    /// Name of the state cookie for browser-binding CSRF protection.
    /// Default: "AuthState".
    /// </summary>
    public string StateCookieName { get; set; } = "AuthState";

    /// <summary>
    /// Callback URL path (relative) for OAuth callbacks. Default: "/auth/callback".
    /// </summary>
    public string CallbackPath { get; set; } = "/auth/callback";

    /// <summary>
    /// Interval in minutes between AuthFlowState cleanup sweeper cycles. Default: 5.
    /// Must be greater than 0; validated on startup.
    /// </summary>
    public int CleanupIntervalMinutes { get; set; } = 5;

    /// <summary>
    /// How often the enterprise provisioning sweep runs, in minutes (GU-69). Default: 5.
    /// </summary>
    public int EnterpriseSweepIntervalMinutes { get; set; } = 5;

    /// <summary>
    /// How long an enterprise organization may stay in Provisioning before the sweep removes it and its realm, in
    /// minutes (GU-69). Far above a creation's duration (seconds). Default: 10.
    /// </summary>
    public int EnterpriseProvisioningTimeoutMinutes { get; set; } = 10;

    /// <summary>
    /// How often the sweep compares every enterprise realm's session times and password length with the settings
    /// and fixes differences, in hours (GU-69: a missed settings event still reaches Keycloak). Default: 24.
    /// </summary>
    public int EnterpriseRealmCheckIntervalHours { get; set; } = 24;

    /// <summary>
    /// Number of days to retain terminal AuthFlowState rows before hard deletion. Default: 7.
    /// Must be 0 or greater; validated on startup. 0 = delete immediately after termination.
    /// </summary>
    public int RetentionDays { get; set; } = 7;

    /// <summary>
    /// Allows the in-memory token revocation store in the Production environment. Default: false.
    /// <para>
    /// The in-memory store is per process: with several instances, only the instance that handled a
    /// leave knows about it, and the others accept the old token until it expires (at most the token
    /// lifetime). Production refuses to start with that store unless this is set. Set it only for a
    /// single-instance deployment, until the caching module provides a shared store (Phase 15, GU-47).
    /// </para>
    /// </summary>
    public bool AllowInMemoryTokenRevocationStore { get; set; }

    /// <summary>
    /// Extra path prefixes the host/token reconciliation check skips, in addition to the built-in
    /// <c>/auth</c> and <c>/tenant-selection</c>, which are always exempt. A prefix matches the path
    /// itself and anything below it on a segment boundary, ignoring case: <c>/swagger</c> exempts
    /// <c>/swagger</c> and <c>/swagger/index.html</c>, not <c>/swaggerx</c>.
    /// <para>
    /// Each exemption lets an authenticated request reach the endpoint even when the request host
    /// belongs to a different tenant than the token. Only exempt paths that serve no tenant data,
    /// and add development-only exemptions (for example <c>/swagger</c>) in development configuration only.
    /// </para>
    /// </summary>
    public List<string> HostTokenCheckExemptPathPrefixes { get; set; } = [];

    /// <summary>
    /// Slugs no organization may have, added to <see cref="GroundUp.Auth.Core.AuthReservedSlugs.BuiltIn"/>
    /// (GU-117): the application's own top-level address words, for example <c>projects</c> or
    /// <c>session</c>, so that <c>/{slug}/…</c> never collides with one of its pages. Compared without
    /// regard to case. Creating an organization skips a reserved slug as it skips a taken one.
    /// </summary>
    public List<string> ReservedSlugs { get; set; } = [];

    /// <summary>
    /// How often each instance reloads the Active client key from the database, in seconds (GU-143). A rotation
    /// switches keys only after every client has the new one, and keeps the old one published for
    /// <see cref="ClientKeyRetiringGraceMinutes"/>, which must be longer than this. Default: 60.
    /// </summary>
    public int ClientKeyReloadSeconds { get; set; } = 60;

    /// <summary>
    /// How long a replaced client key stays published before it is removed from every client, in minutes (GU-143):
    /// longer than <see cref="ClientKeyReloadSeconds"/> plus an assertion's 60 seconds plus clock skew, so no
    /// instance is still signing with it. Default: 15.
    /// </summary>
    public int ClientKeyRetiringGraceMinutes { get; set; } = 15;

    /// <summary>How often the client key rotation runs, in minutes (GU-143). Default: 5.</summary>
    public int ClientKeyRotationIntervalMinutes { get; set; } = 5;

    /// <summary>How many identity provider clients a rotation updates at once (GU-143, G5). Default: 4.</summary>
    public int ClientKeyPublishConcurrency { get; set; } = 4;

    /// <summary>
    /// How long a rotation may stay on one step before the health check reports it stuck, in minutes (GU-143): a New
    /// key not yet on every client, or a replaced key past its grace period still on one. Default: 60.
    /// </summary>
    public int ClientKeyRotationStuckMinutes { get; set; } = 60;

    /// <summary>
    /// The identity provider's login theme for every new enterprise organization's realm (GU-167), so its sign-in pages
    /// look like the application's. Empty (the default): the identity provider's own theme. The theme must be installed
    /// on the identity provider; GroundUp does not ship one.
    /// </summary>
    public string EnterpriseLoginTheme { get; set; } = string.Empty;
}
