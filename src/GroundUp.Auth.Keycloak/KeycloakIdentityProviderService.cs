using System.IdentityModel.Tokens.Jwt;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using GroundUp.Auth.Core.Dtos;
using GroundUp.Auth.Core.Enums;
using GroundUp.Auth.Keycloak.Models;
using GroundUp.Auth.Services;
using GroundUp.Auth.Services.Configuration;
using GroundUp.Core.Results;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace GroundUp.Auth.Keycloak;

/// <summary>
/// Keycloak implementation of <see cref="IIdentityProviderService"/>.
/// Handles OAuth2 code exchange, JWT validation via JWKS, and userinfo retrieval.
/// Uses the "KeycloakIdp" named HttpClient via <see cref="IHttpClientFactory"/>.
/// </summary>
internal sealed class KeycloakIdentityProviderService : IIdentityProviderService
{
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly IOptionsMonitor<KeycloakOptions> _options;
    private readonly JwksCache _jwksCache;
    private readonly KeycloakClientAuthentication _clientAuthentication;
    private readonly ILogger<KeycloakIdentityProviderService> _logger;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    /// <summary>
    /// Initializes a new instance of the <see cref="KeycloakIdentityProviderService"/> class.
    /// </summary>
    /// <param name="httpClientFactory">The HTTP client factory for creating named clients.</param>
    /// <param name="options">The options monitor providing current Keycloak configuration.</param>
    /// <param name="jwksCache">The per-issuer JWKS key cache.</param>
    /// <param name="clientAuthentication">Authenticates the API as the app client (GU-143, <c>private_key_jwt</c>).</param>
    /// <param name="logger">The logger instance.</param>
    public KeycloakIdentityProviderService(
        IHttpClientFactory httpClientFactory,
        IOptionsMonitor<KeycloakOptions> options,
        JwksCache jwksCache,
        KeycloakClientAuthentication clientAuthentication,
        ILogger<KeycloakIdentityProviderService> logger)
    {
        _httpClientFactory = httpClientFactory;
        _options = options;
        _jwksCache = jwksCache;
        _clientAuthentication = clientAuthentication;
        _logger = logger;
    }

    /// <inheritdoc />
    public async Task<TokenResponseDto?> ExchangeCodeForTokensAsync(
        string code,
        string redirectUri,
        string? realm = null,
        string? clientId = null,
        string? codeVerifier = null)
    {
        var opts = _options.CurrentValue;
        var effectiveRealm = realm ?? opts.SharedRealmName;
        var effectiveClientId = clientId ?? opts.AppClientId;

        var formParams = new Dictionary<string, string>
        {
            ["grant_type"] = "authorization_code",
            ["code"] = code,
            ["redirect_uri"] = redirectUri
        };

        if (codeVerifier is not null)
        {
            formParams["code_verifier"] = codeVerifier;
        }

        // GU-143: the API proves it is the app client with a signed assertion; a stolen code alone is useless
        var response = await _clientAuthentication.PostAsync(
            "KeycloakIdp", effectiveRealm, KeycloakClientAuthentication.TokenEndpoint, effectiveClientId,
            ClientKeyPurpose.KeycloakClients, formParams, CancellationToken.None);

        if (response.Failure is { } failure)
        {
            _logger.LogWarning("Token exchange for realm {Realm} was not made: {Reason}", effectiveRealm, failure.Message);
            return null;
        }

        if (!response.IsSuccess)
        {
            _logger.LogDebug(
                "Token exchange returned non-success status {StatusCode} for realm {Realm}",
                (int?)response.Status,
                effectiveRealm);
            return null;
        }

        var tokenResponse = JsonSerializer.Deserialize<KeycloakTokenResponse>(response.Body!, JsonOptions);

        if (tokenResponse is null || string.IsNullOrWhiteSpace(tokenResponse.AccessToken))
        {
            throw new InvalidOperationException(
                "Keycloak token endpoint returned HTTP 200 but the response body was malformed or missing access_token.");
        }

        return new TokenResponseDto(
            tokenResponse.AccessToken,
            tokenResponse.RefreshToken,
            tokenResponse.ExpiresIn,
            tokenResponse.IdToken);
    }

    /// <summary>Keycloak's PAR endpoint, under a realm.</summary>
    internal const string ParEndpoint = "protocol/openid-connect/ext/par/request";

    /// <inheritdoc />
    public async Task<OperationResult<PushedAuthorizationRequestDto>> PushAuthorizationRequestAsync(
        string realm, IReadOnlyDictionary<string, string> parameters, CancellationToken cancellationToken = default)
    {
        var clientId = parameters.TryGetValue("client_id", out var requested) && !string.IsNullOrWhiteSpace(requested)
            ? requested
            : _options.CurrentValue.AppClientId;

        // The parameters (state, nonce, PKCE challenge) and the request_uri are never logged (Requirement 7.4)
        KeycloakEndpointResponse response;
        try
        {
            response = await _clientAuthentication.PostAsync(
                "KeycloakIdp", realm, ParEndpoint, clientId, ClientKeyPurpose.KeycloakClients, parameters, cancellationToken);
        }
        catch (Exception ex) when (ex is HttpRequestException || (ex is TaskCanceledException && !cancellationToken.IsCancellationRequested))
        {
            _logger.LogWarning(ex, "The pushed authorization request for realm {Realm} could not be sent", realm);
            return IdpError();
        }

        if (response.Failure is { } failure)
        {
            // No usable key, or the issuer could not be read: already logged where it happened
            return failure.AsFailure<PushedAuthorizationRequestDto>();
        }

        if (!response.IsSuccess)
        {
            _logger.LogWarning(
                "Keycloak refused the pushed authorization request for realm {Realm}: HTTP {StatusCode} {Error}",
                realm, (int?)response.Status, ErrorOf(response.Body));
            return IdpError();
        }

        var pushed = JsonSerializer.Deserialize<KeycloakParResponse>(response.Body!, JsonOptions);
        if (pushed is null || string.IsNullOrWhiteSpace(pushed.RequestUri))
        {
            _logger.LogWarning("Keycloak answered the pushed authorization request for realm {Realm} without a request_uri", realm);
            return IdpError();
        }

        return OperationResult<PushedAuthorizationRequestDto>.Ok(new PushedAuthorizationRequestDto(pushed.RequestUri, pushed.ExpiresIn));
    }

    private static OperationResult<PushedAuthorizationRequestDto> IdpError() => OperationResult<PushedAuthorizationRequestDto>.Fail(
        "The identity provider could not start the sign-in.", 502, GroundUp.Auth.Core.AuthErrorCodes.IdpError);

    /// <summary>The OAuth <c>error</c> code of a refusal (never its description, which may echo the request).</summary>
    private static string? ErrorOf(string? body)
    {
        if (string.IsNullOrWhiteSpace(body))
        {
            return null;
        }

        try
        {
            using var document = JsonDocument.Parse(body);
            return document.RootElement.ValueKind == JsonValueKind.Object && document.RootElement.TryGetProperty("error", out var error)
                ? error.GetString()
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>Keycloak's PAR response (RFC 9126 §2.2).</summary>
    private sealed record KeycloakParResponse(
        [property: System.Text.Json.Serialization.JsonPropertyName("request_uri")] string? RequestUri,
        [property: System.Text.Json.Serialization.JsonPropertyName("expires_in")] int ExpiresIn);

    /// <inheritdoc />
    public async Task<bool> ValidateTokenAsync(string token)
    {
        try
        {
            var opts = _options.CurrentValue;
            var expectedPrefix = $"{opts.InternalBaseUrl.TrimEnd('/')}/realms/";

            // Peek at the issuer claim from the token payload without full validation
            var issuer = PeekIssuerFromToken(token);

            if (issuer is null || !issuer.StartsWith(expectedPrefix, StringComparison.OrdinalIgnoreCase))
            {
                _logger.LogDebug("Token issuer {Issuer} does not match expected prefix {Prefix}", issuer, expectedPrefix);
                return false;
            }

            var signingKeys = await _jwksCache.GetKeysForIssuerAsync(issuer, CancellationToken.None);

            var validationParameters = CreateValidationParameters(signingKeys, expectedPrefix);

            try
            {
                var handler = new JwtSecurityTokenHandler();
                handler.ValidateToken(token, validationParameters, out _);
                return true;
            }
            catch (SecurityTokenSignatureKeyNotFoundException)
            {
                // Unknown kid — refresh JWKS and retry once
                _logger.LogDebug("Unknown signing key for issuer {Issuer}, refreshing JWKS", issuer);
                var refreshedKeys = await _jwksCache.RefreshKeysForIssuerAsync(issuer, CancellationToken.None);
                var retryParams = CreateValidationParameters(refreshedKeys, expectedPrefix);

                var handler = new JwtSecurityTokenHandler();
                handler.ValidateToken(token, retryParams, out _);
                return true;
            }
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Token validation failed");
            return false;
        }
    }

    /// <inheritdoc />
    public async Task<ExternalUserInfo?> GetUserInfoAsync(string accessToken, string? realm = null)
    {
        var opts = _options.CurrentValue;
        var effectiveRealm = string.IsNullOrWhiteSpace(realm) ? opts.SharedRealmName : realm;
        var userinfoUrl = $"{opts.InternalBaseUrl.TrimEnd('/')}/realms/{Uri.EscapeDataString(effectiveRealm)}/protocol/openid-connect/userinfo";

        var client = _httpClientFactory.CreateClient("KeycloakIdp");

        using var request = new HttpRequestMessage(HttpMethod.Get, userinfoUrl);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

        var response = await client.SendAsync(request);

        if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
        {
            return null;
        }

        if (!response.IsSuccessStatusCode)
        {
            _logger.LogWarning(
                "Userinfo endpoint returned non-success status {StatusCode}",
                (int)response.StatusCode);
            return null;
        }

        var json = await response.Content.ReadAsStringAsync();
        var claims = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(json, JsonOptions);

        if (claims is null)
        {
            _logger.LogWarning("Userinfo response could not be deserialized");
            return null;
        }

        var sub = GetStringClaim(claims, "sub");
        var email = GetStringClaim(claims, "email");

        if (sub is null || email is null)
        {
            _logger.LogWarning("Userinfo response missing required claims (sub or email)");
            return null;
        }

        var displayName = GetStringClaim(claims, "name") ?? GetStringClaim(claims, "preferred_username");

        // Build attributes from remaining claims
        var reservedClaims = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "sub", "email", "name", "preferred_username"
        };

        Dictionary<string, string>? attributes = null;

        foreach (var (key, value) in claims)
        {
            if (reservedClaims.Contains(key))
            {
                continue;
            }

            var stringValue = value.ValueKind switch
            {
                JsonValueKind.String => value.GetString(),
                JsonValueKind.True => "true",
                JsonValueKind.False => "false",
                JsonValueKind.Number => value.GetRawText(),
                _ => value.GetRawText()
            };

            if (stringValue is not null)
            {
                attributes ??= new Dictionary<string, string>();
                attributes[key] = stringValue;
            }
        }

        return new ExternalUserInfo(sub, email, displayName, attributes);
    }

    /// <summary>
    /// Peeks at the issuer (iss) claim from the token payload by decoding the base64 middle segment
    /// without performing full JWT validation.
    /// </summary>
    private static string? PeekIssuerFromToken(string token)
    {
        var parts = token.Split('.');
        if (parts.Length != 3)
        {
            return null;
        }

        try
        {
            var payload = parts[1];

            // Add padding if necessary for base64url decoding
            var remainder = payload.Length % 4;
            var padded = remainder switch
            {
                2 => payload + "==",
                3 => payload + "=",
                _ => payload
            };

            var base64 = padded.Replace('-', '+').Replace('_', '/');
            var bytes = Convert.FromBase64String(base64);
            var json = Encoding.UTF8.GetString(bytes);

            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.TryGetProperty("iss", out var issProp) && issProp.ValueKind == JsonValueKind.String)
            {
                return issProp.GetString();
            }

            return null;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// Creates token validation parameters for JWT validation.
    /// </summary>
    private static TokenValidationParameters CreateValidationParameters(
        ICollection<SecurityKey> signingKeys,
        string expectedIssuerPrefix)
    {
        return new TokenValidationParameters
        {
            ValidateIssuerSigningKey = true,
            IssuerSigningKeys = signingKeys,
            ValidateLifetime = true,
            ValidateIssuer = true,
            IssuerValidator = (issuer, _, _) =>
            {
                if (issuer.StartsWith(expectedIssuerPrefix, StringComparison.OrdinalIgnoreCase))
                {
                    return issuer;
                }

                throw new SecurityTokenInvalidIssuerException(
                    $"Token issuer '{issuer}' does not match expected prefix '{expectedIssuerPrefix}'.");
            },
            ValidateAudience = false
        };
    }

    /// <summary>
    /// Extracts a string claim value from the claims dictionary.
    /// </summary>
    private static string? GetStringClaim(Dictionary<string, JsonElement> claims, string claimName)
    {
        if (claims.TryGetValue(claimName, out var value) && value.ValueKind == JsonValueKind.String)
        {
            return value.GetString();
        }

        return null;
    }
}
