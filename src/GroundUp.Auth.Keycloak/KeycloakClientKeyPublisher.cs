using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using GroundUp.Auth.Core;
using GroundUp.Auth.Core.Abstractions;
using GroundUp.Auth.Core.Dtos;
using GroundUp.Auth.Services.Configuration;
using GroundUp.Core;
using GroundUp.Core.Results;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace GroundUp.Auth.Keycloak;

/// <summary>
/// Keycloak's side of the client key rotation (GU-143 design §6.2): writes the API's public keys into each client
/// the API uses and reads back which it carries. The shared realm's clients (the admin client and the app client)
/// are written with the admin client's token, which has <c>manage-clients</c> there; an enterprise realm's app client
/// with the provisioning client's token, which administers the realms it created. The master-realm provisioning
/// client is not a target: only the setup wizard can update it (D10).
/// </summary>
internal sealed class KeycloakClientKeyPublisher : IClientKeyPublisher
{
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly IOptionsMonitor<KeycloakOptions> _options;
    private readonly AdminTokenCache _adminToken;
    private readonly ProvisioningTokenCache _provisioningToken;
    private readonly ILogger<KeycloakClientKeyPublisher> _logger;

    /// <summary>
    /// Initializes a new instance of <see cref="KeycloakClientKeyPublisher"/>.
    /// </summary>
    public KeycloakClientKeyPublisher(
        IHttpClientFactory httpClientFactory,
        IOptionsMonitor<KeycloakOptions> options,
        AdminTokenCache adminToken,
        ProvisioningTokenCache provisioningToken,
        ILogger<KeycloakClientKeyPublisher> logger)
    {
        _httpClientFactory = httpClientFactory;
        _options = options;
        _adminToken = adminToken;
        _provisioningToken = provisioningToken;
        _logger = logger;
    }

    /// <inheritdoc />
    public bool IsConfigured
    {
        get
        {
            var o = _options.CurrentValue;
            return !string.IsNullOrWhiteSpace(o.InternalBaseUrl)
                && !string.IsNullOrWhiteSpace(o.SharedRealmName)
                && !string.IsNullOrWhiteSpace(o.AdminClientId)
                && !string.IsNullOrWhiteSpace(o.AppClientId);
        }
    }

    /// <inheritdoc />
    public Task<IReadOnlyList<ClientKeyTarget>> ListTargetsAsync(IReadOnlyList<string> enterpriseRealms, CancellationToken cancellationToken = default)
    {
        var o = _options.CurrentValue;
        var targets = new List<ClientKeyTarget>
        {
            new(o.SharedRealmName, o.AdminClientId, IsEnterpriseRealm: false),
            new(o.SharedRealmName, o.AppClientId, IsEnterpriseRealm: false)
        };
        targets.AddRange(enterpriseRealms.Select(realm => new ClientKeyTarget(realm, o.AppClientId, IsEnterpriseRealm: true)));
        return Task.FromResult<IReadOnlyList<ClientKeyTarget>>(targets);
    }

    /// <inheritdoc />
    public async Task<OperationResult<ClientKeyTargetState>> ReadAsync(ClientKeyTarget target, CancellationToken cancellationToken = default)
    {
        var found = await FindClientAsync(target, cancellationToken);
        if (!found.Success)
        {
            return found.AsFailure<ClientKeyTargetState>();
        }

        return OperationResult<ClientKeyTargetState>.Ok(found.Data!.State);
    }

    /// <inheritdoc />
    public async Task<OperationResult> PublishAsync(ClientKeyTarget target, IReadOnlyList<JsonWebKeyDto> keys, CancellationToken cancellationToken = default)
    {
        var found = await FindClientAsync(target, cancellationToken);
        if (!found.Success)
        {
            return found.AsFailure();
        }

        if (found.Data!.Client is not { } client || found.Data.Id is not { } id)
        {
            return OperationResult.Fail($"Client {target.ClientId} does not exist in realm {target.Realm}.", 404, ErrorCodes.NotFound);
        }

        // Keycloak's PUT replaces the client, so the whole representation read just now goes back with the keys changed;
        // an app client also keeps requiring PAR (a client changed by hand is put right at the daily check)
        KeycloakClientKeys.Apply(client, keys, requirePushedAuthorization: target.ClientId == _options.CurrentValue.AppClientId);
        var token = await TokenForAsync(target, cancellationToken);
        if (token is null)
        {
            return NoToken(target);
        }

        using var http = CreateClient(token);
        using var response = await http.PutAsJsonAsync(Url($"admin/realms/{Uri.EscapeDataString(target.Realm)}/clients/{Uri.EscapeDataString(id)}"), client, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            _logger.LogWarning("Keycloak refused to update client {ClientId} in realm {Realm}: HTTP {StatusCode}", target.ClientId, target.Realm, (int)response.StatusCode);
            return OperationResult.Fail("The identity provider refused to update the client.", 502, AuthErrorCodes.IdpError);
        }

        return OperationResult.Ok();
    }

    private sealed record FoundClient(ClientKeyTargetState State, JsonObject? Client, string? Id);

    private async Task<OperationResult<FoundClient>> FindClientAsync(ClientKeyTarget target, CancellationToken cancellationToken)
    {
        var token = await TokenForAsync(target, cancellationToken);
        if (token is null)
        {
            return NoToken(target).AsFailure<FoundClient>();
        }

        try
        {
            using var http = CreateClient(token);
            using var response = await http.GetAsync(
                Url($"admin/realms/{Uri.EscapeDataString(target.Realm)}/clients?clientId={Uri.EscapeDataString(target.ClientId)}"), cancellationToken);
            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                return OperationResult<FoundClient>.Ok(new FoundClient(ClientKeyTargetState.RealmMissing, null, null));
            }

            if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning("Keycloak refused to read client {ClientId} in realm {Realm}: HTTP {StatusCode}", target.ClientId, target.Realm, (int)response.StatusCode);
                return OperationResult<FoundClient>.Fail("The identity provider refused to read the client.", 502, AuthErrorCodes.IdpError);
            }

            var clients = JsonNode.Parse(await response.Content.ReadAsStringAsync(cancellationToken)) as JsonArray;
            if (clients is not { Count: > 0 } || clients[0] is not JsonObject client)
            {
                return OperationResult<FoundClient>.Ok(new FoundClient(ClientKeyTargetState.ClientMissing, null, null));
            }

            var state = ClientKeyTargetState.Present(KeycloakClientKeys.ReadKids(client));
            return OperationResult<FoundClient>.Ok(new FoundClient(state, client, client["id"]?.GetValue<string>()));
        }
        catch (HttpRequestException ex)
        {
            _logger.LogWarning(ex, "Client {ClientId} in realm {Realm} could not be read", target.ClientId, target.Realm);
            return OperationResult<FoundClient>.Fail("The identity provider could not be reached.", 502, AuthErrorCodes.IdpError);
        }
    }

    private Task<string?> TokenForAsync(ClientKeyTarget target, CancellationToken cancellationToken)
        => target.IsEnterpriseRealm ? _provisioningToken.GetTokenAsync(cancellationToken) : _adminToken.GetTokenAsync(cancellationToken);

    private static OperationResult NoToken(ClientKeyTarget target) => OperationResult.Fail(
        target.IsEnterpriseRealm
            ? "The provisioning client has no token (its key is not on its client, or it is not set up)."
            : "The admin client has no token (its key is not on its client, or it is not set up): repair the Keycloak clients with a master admin's sign-in (POST /api/system/client-keys/repair).",
        503, AuthErrorCodes.IdpError);

    private HttpClient CreateClient(string token)
    {
        var client = _httpClientFactory.CreateClient("KeycloakAdmin");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    private string Url(string path) => $"{_options.CurrentValue.InternalBaseUrl.TrimEnd('/')}/{path}";
}
