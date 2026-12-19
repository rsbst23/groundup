using System.Text.Json;
using System.Text.Json.Serialization;
using GroundUp.Auth.Core;
using GroundUp.Auth.Core.Enums;
using GroundUp.Auth.Services.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace GroundUp.Auth.Keycloak;

/// <summary>
/// Thread-safe cache for a Keycloak service account token. Acquires tokens with the client_credentials grant,
/// authenticated with the API's signed client assertion (GU-143, no client secret), and caches them with a
/// 30-second safety margin. Invalidates the cached token when <see cref="KeycloakOptions"/> changes.
/// One instance per credential: the shared realm's admin client (the default), and the master realm's
/// provisioning client (<see cref="ProvisioningTokenCache"/>, GU-69), which has its own key.
/// </summary>
internal sealed class AdminTokenCache : IDisposable
{
    /// <summary>The credential a token is acquired with: the realm whose token endpoint is used, the client, and whose key signs.</summary>
    internal sealed record Credential(string Realm, string ClientId, ClientKeyPurpose Purpose);

    private readonly Func<KeycloakOptions, Credential> _credential;
    private readonly string _name;
    private readonly SemaphoreSlim _semaphore = new(1, 1);
    private readonly IOptionsMonitor<KeycloakOptions> _options;
    private readonly KeycloakClientAuthentication _authentication;
    private readonly ILogger<AdminTokenCache> _logger;
    private readonly IDisposable? _optionsChangeSubscription;

    private string? _cachedToken;
    private DateTimeOffset _expiresAt = DateTimeOffset.MinValue;

    private const int SafetyMarginSeconds = 30;

    /// <summary>
    /// Initializes a new instance of the <see cref="AdminTokenCache"/> class for the shared realm's admin client.
    /// </summary>
    /// <param name="options">The options monitor providing current Keycloak configuration.</param>
    /// <param name="authentication">Signs the client assertion of each token request.</param>
    /// <param name="logger">The logger instance.</param>
    public AdminTokenCache(
        IOptionsMonitor<KeycloakOptions> options,
        KeycloakClientAuthentication authentication,
        ILogger<AdminTokenCache> logger)
        : this(options, authentication, logger, "admin",
            o => new Credential(o.SharedRealmName, o.AdminClientId, ClientKeyPurpose.KeycloakClients))
    {
    }

    /// <summary>
    /// A cache for another credential (<paramref name="credential"/>), named in its log lines.
    /// </summary>
    internal AdminTokenCache(
        IOptionsMonitor<KeycloakOptions> options,
        KeycloakClientAuthentication authentication,
        ILogger<AdminTokenCache> logger,
        string name,
        Func<KeycloakOptions, Credential> credential)
    {
        _credential = credential;
        _name = name;
        _options = options;
        _authentication = authentication;
        _logger = logger;

        _optionsChangeSubscription = options.OnChange(_ => InvalidateCache());
    }

    /// <summary>
    /// Returns a valid admin token, either from cache or by acquiring a new one via client_credentials grant.
    /// Returns null if token acquisition fails (caller handles the null).
    /// </summary>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A valid admin access token, or null if acquisition failed.</returns>
    public async Task<string?> GetTokenAsync(CancellationToken ct)
    {
        // Fast path: check cache without acquiring semaphore
        if (_cachedToken is not null && DateTimeOffset.UtcNow < _expiresAt)
        {
            return _cachedToken;
        }

        await _semaphore.WaitAsync(ct);
        try
        {
            // Double-check after acquiring semaphore
            if (_cachedToken is not null && DateTimeOffset.UtcNow < _expiresAt)
            {
                return _cachedToken;
            }

            return await AcquireTokenAsync(ct);
        }
        finally
        {
            _semaphore.Release();
        }
    }

    /// <summary>
    /// Releases the semaphore and disposes the options change subscription.
    /// </summary>
    public void Dispose()
    {
        _optionsChangeSubscription?.Dispose();
        _semaphore.Dispose();
    }

    private async Task<string?> AcquireTokenAsync(CancellationToken ct)
    {
        var credential = _credential(_options.CurrentValue);
        if (string.IsNullOrWhiteSpace(credential.ClientId) || string.IsNullOrWhiteSpace(credential.Realm))
        {
            // Not configured (the provisioning credential is optional): nothing to ask Keycloak for
            _logger.LogDebug("No Keycloak {CredentialName} credential is configured.", _name);
            return null;
        }

        try
        {
            var response = await _authentication.PostAsync(
                "KeycloakAdmin", credential.Realm, KeycloakClientAuthentication.TokenEndpoint, credential.ClientId, credential.Purpose,
                new Dictionary<string, string> { ["grant_type"] = "client_credentials" }, ct);

            if (response.Failure is { } failure)
            {
                // No key yet is normal before setup (G1); anything else is worth a Warning
                var level = failure.ErrorCode == AuthErrorCodes.ClientKeyUnavailable ? LogLevel.Debug : LogLevel.Warning;
                _logger.Log(level, "No Keycloak {CredentialName} token: {Reason}", _name, failure.Message);
                Forget();
                return null;
            }

            if (!response.IsSuccess)
            {
                _logger.LogError(
                    "Failed to acquire Keycloak {CredentialName} token. Status: {StatusCode}",
                    _name, (int?)response.Status);
                Forget();
                return null;
            }

            var tokenResponse = JsonSerializer.Deserialize<AdminTokenResponse>(response.Body!);
            if (tokenResponse is null || string.IsNullOrWhiteSpace(tokenResponse.AccessToken))
            {
                _logger.LogError("Keycloak {CredentialName} token response was empty or malformed.", _name);
                Forget();
                return null;
            }

            _cachedToken = tokenResponse.AccessToken;
            _expiresAt = DateTimeOffset.UtcNow.AddSeconds(tokenResponse.ExpiresIn - SafetyMarginSeconds);

            return _cachedToken;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "Exception while acquiring Keycloak {CredentialName} token.", _name);
            Forget();
            return null;
        }
    }

    /// <summary>
    /// Drops the cached token, so the next call gets a new one. Keycloak's admin API checks the roles carried in the
    /// token, so after a call that gives this client new roles (creating a realm, GU-69) the old token does not have them.
    /// </summary>
    public void Invalidate() => Forget();

    private void Forget()
    {
        _cachedToken = null;
        _expiresAt = DateTimeOffset.MinValue;
    }

    private void InvalidateCache()
    {
        Forget();
        // Debug: options change notifications arrive several times per configuration reload (GU-123)
        _logger.LogDebug("Admin token cache invalidated due to options change.");
    }

    /// <summary>
    /// Internal token response model for the client_credentials grant.
    /// </summary>
    private sealed record AdminTokenResponse(
        [property: JsonPropertyName("access_token")] string AccessToken,
        [property: JsonPropertyName("expires_in")] int ExpiresIn);
}