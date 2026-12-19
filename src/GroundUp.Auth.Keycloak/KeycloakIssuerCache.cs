using System.Collections.Concurrent;
using System.Net.Http.Json;
using System.Text.Json.Serialization;
using GroundUp.Auth.Services.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace GroundUp.Auth.Keycloak;

/// <summary>
/// Each realm's issuer as Keycloak reports it to the API (GU-143 design §5): the audience of a client assertion.
/// Keycloak checks the audience against the issuer it computes for that request, so it is read from the discovery
/// document at the address the API uses (<see cref="KeycloakOptions.InternalBaseUrl"/>): right whether the API
/// reaches Keycloak by its public name or an internal one. Cached per realm until <see cref="Invalidate"/>.
/// </summary>
internal sealed class KeycloakIssuerCache
{
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly IOptionsMonitor<KeycloakOptions> _options;
    private readonly ILogger<KeycloakIssuerCache> _logger;
    private readonly ConcurrentDictionary<string, string> _issuers = new(StringComparer.Ordinal);

    /// <summary>
    /// Initializes a new instance of <see cref="KeycloakIssuerCache"/>.
    /// </summary>
    public KeycloakIssuerCache(IHttpClientFactory httpClientFactory, IOptionsMonitor<KeycloakOptions> options, ILogger<KeycloakIssuerCache> logger)
    {
        _httpClientFactory = httpClientFactory;
        _options = options;
        _logger = logger;
    }

    /// <summary>The issuer of <paramref name="realm"/>, or null when Keycloak cannot be read.</summary>
    public async Task<string?> GetAsync(string realm, CancellationToken cancellationToken)
    {
        if (_issuers.TryGetValue(realm, out var cached))
        {
            return cached;
        }

        var url = $"{_options.CurrentValue.InternalBaseUrl.TrimEnd('/')}/realms/{Uri.EscapeDataString(realm)}/.well-known/openid-configuration";
        try
        {
            var client = _httpClientFactory.CreateClient("KeycloakIdp");
            using var response = await client.GetAsync(url, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning("Keycloak's discovery document for realm {Realm} returned HTTP {StatusCode}", realm, (int)response.StatusCode);
                return null;
            }

            var discovery = await response.Content.ReadFromJsonAsync<Discovery>(cancellationToken);
            if (string.IsNullOrWhiteSpace(discovery?.Issuer))
            {
                _logger.LogWarning("Keycloak's discovery document for realm {Realm} has no issuer", realm);
                return null;
            }

            _issuers[realm] = discovery.Issuer;
            return discovery.Issuer;
        }
        catch (HttpRequestException ex)
        {
            _logger.LogWarning(ex, "Keycloak's discovery document for realm {Realm} could not be read", realm);
            return null;
        }
    }

    /// <summary>Forgets <paramref name="realm"/>'s issuer (an assertion with it was refused).</summary>
    public void Invalidate(string realm) => _issuers.TryRemove(realm, out _);

    private sealed record Discovery([property: JsonPropertyName("issuer")] string? Issuer);
}
