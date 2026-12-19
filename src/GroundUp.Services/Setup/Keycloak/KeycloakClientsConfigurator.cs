namespace GroundUp.Services.Setup.Keycloak;

using System.Net;
using GroundUp.Core.Abstractions;
using GroundUp.Core.Configuration;
using GroundUp.Core.Results;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

/// <summary>
/// Puts the Keycloak clients the API uses in step with its keys (GU-143), signed in once to Keycloak's master realm:
/// the shared realm's admin client (created when missing, its roles checked) and app client (signed JWT, PAR
/// required), and the master realm's provisioning client (only <c>create-realm</c>) with its own key. The setup step
/// <c>keycloak-bootstrap</c> runs it during setup; a System Admin's repair runs it afterwards, when only the master admin
/// can bring the clients back (keys out of step G2, a lost master key G3, replacing the provisioning key D10). The
/// master admin's credentials are used for this call only and never stored.
/// </summary>
public sealed class KeycloakClientsConfigurator
{
    private readonly KeycloakAdminHttpClient _keycloakClient;
    private readonly ISettingsService _settings;
    private readonly IOptions<SetupOptions> _setupOptions;
    private readonly ISetupClientKeys? _setupClientKeys;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of <see cref="KeycloakClientsConfigurator"/>. Without <paramref name="setupClientKeys"/>
    /// (an application using the wizard without the auth module) configuring is refused: the clients need the API's keys.
    /// </summary>
    public KeycloakClientsConfigurator(
        KeycloakAdminHttpClient keycloakClient,
        ISettingsService settings,
        IOptions<SetupOptions> setupOptions,
        ISetupClientKeys? setupClientKeys,
        ILogger logger)
    {
        _keycloakClient = keycloakClient;
        _settings = settings;
        _setupOptions = setupOptions;
        _setupClientKeys = setupClientKeys;
        _logger = logger;
    }

    /// <summary>
    /// Signs in to the master realm with <paramref name="username"/> and <paramref name="password"/> and configures the
    /// three clients. Reads the identity provider settings the setup wizard stored (<c>auth.keycloak.public-base-url</c>,
    /// <c>shared-realm-name</c>, <c>app-client-id</c>) and the client ids the application names
    /// (<c>GroundUp:Setup:Keycloak</c>). Idempotent. 400 <c>keycloak_credentials_rejected</c> for wrong credentials,
    /// 412 when the app client does not exist, 502 <c>keycloak_error</c> for any other Keycloak failure.
    /// </summary>
    public async Task<OperationResult<KeycloakClientsResult>> ConfigureAsync(
        string username, string password, bool replaceProvisioningKey, bool immediately, CancellationToken ct = default)
    {
        if (_setupClientKeys is null)
        {
            return OperationResult<KeycloakClientsResult>.Fail(
                "The Keycloak clients authenticate with the API's keys, which the auth module provides; register it (AddGroundUpAuth).",
                500, "client_keys_missing");
        }

        var baseUrl = (await _settings.GetAsync<string>("auth.keycloak.public-base-url", ct)).Data;
        var realm = (await _settings.GetAsync<string>("auth.keycloak.shared-realm-name", ct)).Data;
        if (string.IsNullOrWhiteSpace(baseUrl) || string.IsNullOrWhiteSpace(realm))
        {
            return OperationResult<KeycloakClientsResult>.Fail(
                "The identity provider is not set up: complete the setup step identity-provider first.", 412, "precondition_step_missing");
        }

        try
        {
            var accessToken = (await _keycloakClient.AcquireAdminTokenAsync(baseUrl, username, password, ct)).AccessToken;

            // The admin client: created or reused; its roles checked every time
            // The application names it (GroundUp:Setup:Keycloak:AdminClientId, GU-115)
            var adminClientId = _setupOptions.Value.Keycloak.AdminClientId;
            var client = await _keycloakClient.GetClientByClientIdAsync(baseUrl, realm, accessToken, adminClientId, ct);
            if (client is not null)
            {
                _logger.LogDebug("Client {ClientId} already exists in realm {Realm}; reusing", adminClientId, realm);
            }
            else
            {
                _logger.LogInformation("Creating service-account client {ClientId} in realm {Realm}", adminClientId, realm);
                client = await _keycloakClient.CreateServiceAccountClientAsync(baseUrl, realm, accessToken, adminClientId, ct);
            }

            var currentRoles = await _keycloakClient.GetServiceAccountRolesAsync(baseUrl, realm, accessToken, client.Id, ct);
            var missingRoles = KeycloakAdminHttpClient.RequiredRealmManagementRoles
                .Except(currentRoles, StringComparer.OrdinalIgnoreCase)
                .ToList();
            if (missingRoles.Count > 0)
            {
                _logger.LogInformation("Adding {Count} missing realm-management roles to {ClientId}: {Roles}",
                    missingRoles.Count, adminClientId, string.Join(", ", missingRoles));
                await _keycloakClient.AddServiceAccountRolesAsync(baseUrl, realm, accessToken, client.Id, missingRoles, ct);
            }

            // The API's keys, created when there are none; no client secret is read or kept
            var keys = await _setupClientKeys.PrepareAsync(replaceProvisioningKey, immediately, ct);

            // The admin client and the shared realm's app client sign in with them, the app client requiring PAR (G2:
            // this also brings back clients that are out of step with the keys, as only the master admin can)
            await _keycloakClient.ConfigureSignedJwtAsync(baseUrl, realm, accessToken, client.Id, keys.ClientsJwks, ct);

            var appClientId = (await _settings.GetAsync<string>("auth.keycloak.app-client-id", ct)).Data;
            var appClient = string.IsNullOrWhiteSpace(appClientId)
                ? null
                : await _keycloakClient.GetClientByClientIdAsync(baseUrl, realm, accessToken, appClientId, ct);
            if (appClient is null)
            {
                // Creating it is GU-107; the dev realm import creates it
                return OperationResult<KeycloakClientsResult>.Fail(
                    $"The app client '{appClientId}' does not exist in realm '{realm}'. Create it in Keycloak, then run this step again.",
                    412, "precondition_step_missing");
            }

            await _keycloakClient.ConfigureSignedJwtAsync(
                baseUrl, realm, accessToken, appClient.Id, keys.ClientsJwks, ct, requirePushedAuthorization: true);

            // The provisioning client in the master realm (GU-69), when the application names one, with its own key
            var provisioningClientId = _setupOptions.Value.Keycloak.ProvisioningClientId?.Trim();
            if (!string.IsNullOrEmpty(provisioningClientId))
            {
                var provisioning = await _keycloakClient.EnsureProvisioningClientAsync(baseUrl, accessToken, provisioningClientId, ct);
                if (provisioning.RolesAdded.Count > 0 || provisioning.RolesRemoved.Count > 0)
                {
                    // A new service account always has Keycloak's default roles; an existing one should already be right
                    _logger.Log(provisioning.Created ? LogLevel.Information : LogLevel.Warning,
                        "Provisioning client {ClientId}: roles added {Added}, removed {Removed}",
                        provisioningClientId, string.Join(", ", provisioning.RolesAdded), string.Join(", ", provisioning.RolesRemoved));
                }

                await _keycloakClient.ConfigureSignedJwtAsync(
                    baseUrl, KeycloakAdminHttpClient.MasterRealm, accessToken, provisioning.ClientInternalId, keys.ProvisioningJwks, ct);
            }

            // The keys are on the clients: a New provisioning key becomes Active, keys no longer carried are Retired
            await _setupClientKeys.CompleteAsync(ct);

            return OperationResult<KeycloakClientsResult>.Ok(new KeycloakClientsResult(
                adminClientId, string.IsNullOrEmpty(provisioningClientId) ? null : provisioningClientId));
        }
        catch (HttpRequestException ex) when (ex.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
        {
            _logger.LogError(ex, "Keycloak master admin credentials were rejected (HTTP {StatusCode})", (int?)ex.StatusCode);
            return OperationResult<KeycloakClientsResult>.Fail(
                "Keycloak master admin credentials were rejected by Keycloak.", 400, "keycloak_credentials_rejected");
        }
        catch (HttpRequestException ex)
        {
            _logger.LogError(ex, "Keycloak responded with an error while configuring its clients (HTTP {StatusCode})", (int?)ex.StatusCode);
            return OperationResult<KeycloakClientsResult>.Fail(
                "Keycloak responded with an error while configuring its clients.", 502, "keycloak_error");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "Unexpected error while configuring the Keycloak clients");
            return OperationResult<KeycloakClientsResult>.Fail(
                "Keycloak responded with an error while configuring its clients.", 502, "keycloak_error");
        }
    }
}
