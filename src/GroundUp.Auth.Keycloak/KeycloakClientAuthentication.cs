using System.Net;
using System.Text.Json;
using GroundUp.Auth.Core.Enums;
using GroundUp.Auth.Services.ClientKeys;
using GroundUp.Auth.Services.Configuration;
using GroundUp.Core.Results;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace GroundUp.Auth.Keycloak;

/// <summary>
/// Every call by which the API authenticates to Keycloak as a client (GU-143 design §5): the token endpoint (code
/// exchange, client credentials) and later PAR. Adds a client assertion signed with the API's key
/// (<c>private_key_jwt</c>); no client secret is ever sent. When Keycloak answers <c>invalid_client</c>, the key may
/// have just rotated on another instance, or the issuer changed: the key and issuer are read again and the call is
/// made once more with a newly signed assertion (Keycloak refuses one used twice, G6).
/// </summary>
internal sealed class KeycloakClientAuthentication
{
    /// <summary>The token endpoint, under a realm.</summary>
    public const string TokenEndpoint = "protocol/openid-connect/token";

    private const string AssertionType = "urn:ietf:params:oauth:client-assertion-type:jwt-bearer";

    private readonly IHttpClientFactory _httpClientFactory;
    private readonly IOptionsMonitor<KeycloakOptions> _options;
    private readonly IClientAssertionSigner _signer;
    private readonly KeycloakIssuerCache _issuers;
    private readonly ILogger<KeycloakClientAuthentication> _logger;

    /// <summary>
    /// Initializes a new instance of <see cref="KeycloakClientAuthentication"/>.
    /// </summary>
    public KeycloakClientAuthentication(
        IHttpClientFactory httpClientFactory,
        IOptionsMonitor<KeycloakOptions> options,
        IClientAssertionSigner signer,
        KeycloakIssuerCache issuers,
        ILogger<KeycloakClientAuthentication> logger)
    {
        _httpClientFactory = httpClientFactory;
        _options = options;
        _signer = signer;
        _issuers = issuers;
        _logger = logger;
    }

    /// <summary>
    /// POSTs <paramref name="form"/> to <paramref name="endpoint"/> of <paramref name="realm"/> as client
    /// <paramref name="clientId"/>, authenticated with the key of <paramref name="purpose"/>, using the named HTTP
    /// client <paramref name="httpClientName"/>. A failure before Keycloak answers (no usable key, the issuer cannot be
    /// read) is in <see cref="KeycloakEndpointResponse.Failure"/>; an HTTP error is thrown as from <see cref="HttpClient"/>.
    /// </summary>
    public async Task<KeycloakEndpointResponse> PostAsync(
        string httpClientName,
        string realm,
        string endpoint,
        string clientId,
        ClientKeyPurpose purpose,
        IReadOnlyDictionary<string, string> form,
        CancellationToken cancellationToken)
    {
        var url = $"{_options.CurrentValue.InternalBaseUrl.TrimEnd('/')}/realms/{Uri.EscapeDataString(realm)}/{endpoint}";
        for (var attempt = 1; ; attempt++)
        {
            var issuer = await _issuers.GetAsync(realm, cancellationToken);
            if (issuer is null)
            {
                return KeycloakEndpointResponse.Failed(OperationResult.Fail(
                    "The identity provider could not be reached.", 502, GroundUp.Auth.Core.AuthErrorCodes.IdpError));
            }

            var assertion = await _signer.CreateAsync(purpose, clientId, issuer, cancellationToken);
            if (!assertion.Success)
            {
                return KeycloakEndpointResponse.Failed(assertion.AsFailure());
            }

            var content = new Dictionary<string, string>(form)
            {
                ["client_id"] = clientId,
                ["client_assertion_type"] = AssertionType,
                ["client_assertion"] = assertion.Data!
            };

            var client = _httpClientFactory.CreateClient(httpClientName);
            using var response = await client.PostAsync(url, new FormUrlEncodedContent(content), cancellationToken);
            var body = await response.Content.ReadAsStringAsync(cancellationToken);

            if (attempt == 1 && IsInvalidClient(response.StatusCode, body))
            {
                // Another instance may have just rotated: read the key and the issuer again, sign anew
                _logger.LogInformation("Keycloak refused the assertion of client {ClientId} in realm {Realm}; trying once more with the current key", clientId, realm);
                _signer.Invalidate(purpose);
                _issuers.Invalidate(realm);
                continue;
            }

            return new KeycloakEndpointResponse(response.StatusCode, body, null);
        }
    }

    /// <summary>
    /// Whether Keycloak refused the client's authentication: any 401 from these endpoints (RFC 6749 §5.2; Keycloak's PAR
    /// endpoint answers 401 <c>invalid_request</c> for a refused assertion), or a 400 with <c>invalid_client</c>.
    /// </summary>
    internal static bool IsInvalidClient(HttpStatusCode status, string body)
    {
        if (status == HttpStatusCode.Unauthorized)
        {
            return true;
        }

        if (status != HttpStatusCode.BadRequest || string.IsNullOrWhiteSpace(body))
        {
            return false;
        }

        try
        {
            using var document = JsonDocument.Parse(body);
            return document.RootElement.ValueKind == JsonValueKind.Object
                && document.RootElement.TryGetProperty("error", out var error)
                && error.GetString() == "invalid_client";
        }
        catch (JsonException)
        {
            return false;
        }
    }
}

/// <summary>
/// What a client-authenticated call to Keycloak returned: its status and body, or why it was not made.
/// </summary>
/// <param name="Status">The HTTP status, or null when the call was not made.</param>
/// <param name="Body">The response body, or null when the call was not made.</param>
/// <param name="Failure">Why the call was not made.</param>
internal sealed record KeycloakEndpointResponse(HttpStatusCode? Status, string? Body, OperationResult? Failure)
{
    /// <summary>Whether Keycloak answered 2xx.</summary>
    public bool IsSuccess => Status is { } status && (int)status is >= 200 and < 300;

    /// <summary>A call that was not made.</summary>
    public static KeycloakEndpointResponse Failed(OperationResult failure) => new(null, null, failure);
}
