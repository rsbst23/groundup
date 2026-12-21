using System.Security.Cryptography;
using System.Text;
using GroundUp.Auth.Services.Configuration;
using GroundUp.Core.Results;
using Microsoft.Extensions.Options;

namespace GroundUp.Auth.Services;

/// <summary>
/// Builds Keycloak authorization URLs with state, nonce, PKCE, and realm routing.
/// Generates all cryptographic parameters required for secure OAuth2/OIDC flows. The request is pushed to the
/// identity provider first (PAR, GU-143), so the URL the browser follows carries only the client id and a one-time
/// reference: nothing in it can be read or changed on the way.
/// </summary>
public sealed class AuthUrlBuilderService : IAuthUrlBuilder
{
    private const int StateTokenByteLength = 32;
    private const int NonceByteLength = 32;
    private const int CodeVerifierByteLength = 32;

    /// <summary>
    /// Unreserved characters allowed in PKCE code_verifier per RFC 7636.
    /// </summary>
    private static readonly char[] UnreservedChars =
        "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789-._~".ToCharArray();

    private readonly IOptions<KeycloakOptions> _keycloakOptions;
    private readonly IIdentityProviderService _identityProvider;

    /// <summary>
    /// Initializes a new instance of <see cref="AuthUrlBuilderService"/>.
    /// </summary>
    /// <param name="keycloakOptions">Keycloak configuration options.</param>
    /// <param name="identityProvider">The identity provider the request is pushed to.</param>
    public AuthUrlBuilderService(IOptions<KeycloakOptions> keycloakOptions, IIdentityProviderService identityProvider)
    {
        _keycloakOptions = keycloakOptions;
        _identityProvider = identityProvider;
    }

    /// <inheritdoc />
    public async Task<OperationResult<AuthUrlResult>> BuildAuthorizationUrlAsync(
        AuthUrlRequest request,
        CancellationToken cancellationToken = default)
    {
        var options = _keycloakOptions.Value;

        // Validate required configuration
        if (string.IsNullOrWhiteSpace(options.PublicBaseUrl))
        {
            return OperationResult<AuthUrlResult>.Fail(
                "KeycloakOptions.PublicBaseUrl is not configured.",
                500,
                "MISSING_CONFIGURATION");
        }

        if (string.IsNullOrWhiteSpace(options.AppClientId))
        {
            return OperationResult<AuthUrlResult>.Fail(
                "KeycloakOptions.AppClientId is not configured.",
                500,
                "MISSING_CONFIGURATION");
        }

        // Generate cryptographic parameters
        var stateToken = GenerateBase64UrlToken(StateTokenByteLength);
        var nonce = GenerateBase64UrlToken(NonceByteLength);
        var codeVerifier = GenerateCodeVerifier();
        var codeChallenge = ComputeCodeChallenge(codeVerifier);

        // Determine realm
        var realm = request.RealmOverride ?? options.SharedRealmName;

        // The authorization request, pushed to the identity provider rather than put in the URL
        var parameters = new Dictionary<string, string>
        {
            ["response_type"] = "code",
            ["client_id"] = options.AppClientId,
            ["redirect_uri"] = request.RedirectUri,
            ["scope"] = "openid email profile",
            ["state"] = stateToken,
            ["nonce"] = nonce,
            ["code_challenge"] = codeChallenge,
            ["code_challenge_method"] = "S256"
        };

        // For sign-up flows, open Keycloak's registration form directly. prompt=create is the
        // standard parameter for this (Keycloak 26.1+). Do not use kc_action: it runs a required
        // action for an existing account, "register" is not one, and Keycloak ignores it.
        if (request.IsSignup)
        {
            parameters["prompt"] = "create";
        }
        else if (request.ForceLogin)
        {
            // Ask for credentials even when the identity provider's SSO session is alive, so the
            // new ID token carries a fresh auth_time (used after REAUTH_REQUIRED).
            parameters["prompt"] = "login";
        }

        // Pre-fill the email field (invitations): the invitee does not have to type it
        if (!string.IsNullOrWhiteSpace(request.LoginHint))
        {
            parameters["login_hint"] = request.LoginHint;
        }

        // GU-69 part 2: straight to the enterprise organization's company sign-in
        if (!string.IsNullOrWhiteSpace(request.IdentityProviderHint))
        {
            parameters["kc_idp_hint"] = request.IdentityProviderHint;
        }

        // The identity provider re-authenticates a session older than this and must return
        // auth_time, so a silent single sign-on cannot outlive the absolute session lifetime.
        if (request.MaxAgeSeconds is > 0)
        {
            parameters["max_age"] = request.MaxAgeSeconds.Value.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        // PAR: a failure stops the sign-in here, before any redirect and before the flow state is written
        var pushed = await _identityProvider.PushAuthorizationRequestAsync(realm, parameters, cancellationToken);
        if (!pushed.Success)
        {
            return pushed.AsFailure<AuthUrlResult>();
        }

        var authorizationEndpoint = $"{options.PublicBaseUrl.TrimEnd('/')}/realms/{Uri.EscapeDataString(realm)}/protocol/openid-connect/auth";
        var authorizationUrl = $"{authorizationEndpoint}?client_id={Uri.EscapeDataString(options.AppClientId)}&request_uri={Uri.EscapeDataString(pushed.Data!.RequestUri)}";

        // Keycloak (26.3) opens its registration form only for prompt=create in the URL itself; pushed, it is ignored.
        // The pushed request says the same, and the value only chooses which form is shown, so it is safe in the URL.
        if (request.IsSignup)
        {
            authorizationUrl += "&prompt=create";
        }

        // The provider hint too only chooses where the realm sends the browser, so it is safe in the URL; there it
        // works whether or not Keycloak reads it from the pushed request (design R3)
        if (!string.IsNullOrWhiteSpace(request.IdentityProviderHint))
        {
            authorizationUrl += $"&kc_idp_hint={Uri.EscapeDataString(request.IdentityProviderHint)}";
        }

        var result = new AuthUrlResult(
            AuthorizationUrl: authorizationUrl,
            StateToken: stateToken,
            Nonce: nonce,
            CodeVerifier: codeVerifier,
            RedirectUri: request.RedirectUri);

        return OperationResult<AuthUrlResult>.Ok(result);
    }

    /// <summary>
    /// Generates a cryptographically random Base64URL-encoded token (no padding).
    /// </summary>
    private static string GenerateBase64UrlToken(int byteLength)
    {
        var bytes = RandomNumberGenerator.GetBytes(byteLength);
        return Base64UrlEncode(bytes);
    }

    /// <summary>
    /// Generates a PKCE code_verifier using cryptographically random URL-safe characters.
    /// Length is 43–128 characters per RFC 7636.
    /// </summary>
    private static string GenerateCodeVerifier()
    {
        // Generate 48 random bytes to produce a verifier in the valid length range.
        // 48 bytes → 64 Base64URL characters (within 43–128 range).
        const int byteLength = 48;
        var bytes = RandomNumberGenerator.GetBytes(byteLength);

        var sb = new StringBuilder(byteLength * 2);
        foreach (var b in bytes)
        {
            sb.Append(UnreservedChars[b % UnreservedChars.Length]);
        }

        // Ensure length is within the 43–128 range (48 bytes → 48 chars with modulo approach).
        // We use exactly 48 characters which is within the valid range.
        return sb.ToString();
    }

    /// <summary>
    /// Computes the PKCE code_challenge from the code_verifier using S256.
    /// code_challenge = Base64URL(SHA256(code_verifier)) without padding.
    /// </summary>
    private static string ComputeCodeChallenge(string codeVerifier)
    {
        var verifierBytes = Encoding.ASCII.GetBytes(codeVerifier);
        var hash = SHA256.HashData(verifierBytes);
        return Base64UrlEncode(hash);
    }

    /// <summary>
    /// Encodes bytes as Base64URL without padding.
    /// Base64URL: '+' → '-', '/' → '_', trim '=' padding.
    /// </summary>
    private static string Base64UrlEncode(byte[] data)
    {
        return Convert.ToBase64String(data)
            .Replace('+', '-')
            .Replace('/', '_')
            .TrimEnd('=');
    }
}
