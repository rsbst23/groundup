using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using GroundUp.Auth.Keycloak;
using GroundUp.Auth.Services.Configuration;
using GroundUp.Services.Setup.Keycloak;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;

namespace GroundUp.Tests.Integration.Auth.Keycloak;

/// <summary>
/// GU-69 task 2 against a real Keycloak (26.3): the provisioning client the setup wizard creates in the master
/// realm has only <c>create-realm</c>, a second run changes nothing, its token creates a realm and then manages
/// that realm (risk R1), and a shared realm's admin client cannot create realms at all.
/// </summary>
[Collection("Keycloak")]
[Trait("Category", "Integration")]
public sealed class KeycloakProvisioningClientTests
{
    private readonly KeycloakFixture _fixture;
    private readonly KeycloakAdminHttpClient _admin;

    public KeycloakProvisioningClientTests(KeycloakFixture fixture)
    {
        _fixture = fixture;
        _admin = new KeycloakAdminHttpClient(fixture.CreateHttpClient(), NullLogger<KeycloakAdminHttpClient>.Instance);
    }

    [Fact]
    public async Task EnsureProvisioningClientAsync_NewClient_HasOnlyCreateRealm()
    {
        var clientId = NewClientId();
        var masterToken = await _fixture.GetAdminTokenAsync();

        var result = await _admin.EnsureProvisioningClientAsync(_fixture.BaseUrl, masterToken, clientId, CancellationToken.None);

        result.Secret.Should().NotBeNullOrWhiteSpace();
        result.Created.Should().BeTrue();
        result.RolesAdded.Should().Equal(KeycloakAdminHttpClient.CreateRealmRole);
        result.RolesRemoved.Should().Contain("default-roles-master", "a new service account gets Keycloak's default roles");
        var (realmRoles, clientRoles) = await RoleMappingsAsync(clientId);
        realmRoles.Should().Equal(KeycloakAdminHttpClient.CreateRealmRole);
        clientRoles.Should().BeEmpty();
    }

    [Fact]
    public async Task EnsureProvisioningClientAsync_SecondRun_ChangesNothing()
    {
        var clientId = NewClientId();
        var masterToken = await _fixture.GetAdminTokenAsync();
        var first = await _admin.EnsureProvisioningClientAsync(_fixture.BaseUrl, masterToken, clientId, CancellationToken.None);

        var second = await _admin.EnsureProvisioningClientAsync(_fixture.BaseUrl, masterToken, clientId, CancellationToken.None);

        second.Created.Should().BeFalse();
        second.RolesAdded.Should().BeEmpty();
        second.RolesRemoved.Should().BeEmpty();
        second.Secret.Should().Be(first.Secret);
    }

    [Fact]
    public async Task EnsureProvisioningClientAsync_ExtraRoles_AreRemoved()
    {
        var clientId = NewClientId();
        var masterToken = await _fixture.GetAdminTokenAsync();
        await _admin.EnsureProvisioningClientAsync(_fixture.BaseUrl, masterToken, clientId, CancellationToken.None);
        // Someone gives it Keycloak's admin role and the right to manage the test realm
        await GrantAsync(clientId, realmRole: "admin", clientRole: ($"{KeycloakFixture.TestRealmName}-realm", "manage-users"));

        var result = await _admin.EnsureProvisioningClientAsync(_fixture.BaseUrl, masterToken, clientId, CancellationToken.None);

        result.RolesRemoved.Should().Contain("admin").And.Contain($"{KeycloakFixture.TestRealmName}-realm/manage-users");
        var (realmRoles, clientRoles) = await RoleMappingsAsync(clientId);
        realmRoles.Should().Equal(KeycloakAdminHttpClient.CreateRealmRole);
        clientRoles.Should().BeEmpty();
    }

    [Fact]
    public async Task ProvisioningToken_CreatesARealm_ThenManagesIt_AndKeepsThatRightAfterASecondRun()
    {
        var clientId = NewClientId();
        var masterToken = await _fixture.GetAdminTokenAsync();
        await _admin.EnsureProvisioningClientAsync(_fixture.BaseUrl, masterToken, clientId, CancellationToken.None);
        // GU-143: it signs in with the API's key, not a secret
        await _fixture.UseSignedJwtAsync("master", clientId);
        using var cache = CreateProvisioningCache(clientId);
        var token = await cache.GetTokenAsync(CancellationToken.None);
        token.Should().NotBeNull("the provisioning client signs in with client credentials in the master realm");
        var realm = $"org-{Guid.NewGuid():N}";
        using var client = Authorized(token!);

        try
        {
            // R1: create, then manage the realm it created
            (await client.PostAsJsonAsync($"{_fixture.BaseUrl}/admin/realms", new { realm, enabled = true }))
                .StatusCode.Should().Be(HttpStatusCode.Created);

            // Keycloak checks the roles carried in the access token, so the token issued before the realm existed
            // does not cover it; a new token (the provisioner drops its cached one after creating a realm) does
            (await client.PutAsJsonAsync($"{_fixture.BaseUrl}/admin/realms/{realm}", new { realm, displayName = "Acme", enabled = true }))
                .StatusCode.Should().Be(HttpStatusCode.Forbidden);
            cache.Invalidate();
            using var fresh = Authorized((await cache.GetTokenAsync(CancellationToken.None))!);
            (await fresh.PutAsJsonAsync($"{_fixture.BaseUrl}/admin/realms/{realm}", new { realm, displayName = "Acme", enabled = true }))
                .StatusCode.Should().Be(HttpStatusCode.NoContent);
            (await fresh.PostAsJsonAsync($"{_fixture.BaseUrl}/admin/realms/{realm}/clients", new { clientId = "app", publicClient = true }))
                .StatusCode.Should().Be(HttpStatusCode.Created);

            // A second wizard run keeps the roles Keycloak gave it on that realm
            var rerun = await _admin.EnsureProvisioningClientAsync(_fixture.BaseUrl, masterToken, clientId, CancellationToken.None);
            rerun.RolesRemoved.Should().BeEmpty();
            var (_, clientRoles) = await RoleMappingsAsync(clientId);
            clientRoles.Should().NotBeEmpty().And.OnlyContain(role => role.StartsWith($"{realm}-realm/", StringComparison.Ordinal));
            cache.Invalidate();
            using var afterRerun = Authorized((await cache.GetTokenAsync(CancellationToken.None))!);
            (await afterRerun.GetAsync($"{_fixture.BaseUrl}/admin/realms/{realm}")).StatusCode.Should().Be(HttpStatusCode.OK);

            // But not the test realm, which it did not create
            (await afterRerun.GetAsync($"{_fixture.BaseUrl}/admin/realms/{KeycloakFixture.TestRealmName}/users"))
                .StatusCode.Should().Be(HttpStatusCode.Forbidden);
        }
        finally
        {
            using var cleanup = Authorized(masterToken);
            await cleanup.DeleteAsync($"{_fixture.BaseUrl}/admin/realms/{realm}");
        }
    }

    [Fact]
    public async Task SharedRealmAdminClient_CannotCreateARealm()
    {
        // The shared realm's admin client, as the wizard creates it (realm-management roles of its own realm)
        var masterToken = await _fixture.GetAdminTokenAsync();
        var adminClientId = NewClientId();
        var adminClient = await _admin.CreateServiceAccountClientAsync(
            _fixture.BaseUrl, KeycloakFixture.TestRealmName, masterToken, adminClientId, CancellationToken.None);
        await _admin.AddServiceAccountRolesAsync(_fixture.BaseUrl, KeycloakFixture.TestRealmName, masterToken, adminClient.Id,
            KeycloakAdminHttpClient.RequiredRealmManagementRoles, CancellationToken.None);
        var secret = await _admin.GetClientSecretAsync(
            _fixture.BaseUrl, KeycloakFixture.TestRealmName, masterToken, adminClient.Id, CancellationToken.None);
        using var client = Authorized((await NewTokenAsync(adminClientId, secret, KeycloakFixture.TestRealmName))!);

        var response = await client.PostAsJsonAsync($"{_fixture.BaseUrl}/admin/realms", new { realm = $"org-{Guid.NewGuid():N}", enabled = true });

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task ProvisioningTokenCache_NotConfigured_ReturnsNull()
    {
        using var cache = CreateProvisioningCache(clientId: "");

        (await cache.GetTokenAsync(CancellationToken.None)).Should().BeNull();
    }

    private static string NewClientId() => $"provisioning-{Guid.NewGuid():N}"[..28];

    private ProvisioningTokenCache CreateProvisioningCache(string clientId)
    {
        var options = _fixture.CreateOptions();
        options.ProvisioningClientId = clientId;
        var monitor = Substitute.For<IOptionsMonitor<KeycloakOptions>>();
        monitor.CurrentValue.Returns(options);
        monitor.OnChange(Arg.Any<Action<KeycloakOptions, string?>>()).Returns(Substitute.For<IDisposable>());
        return new ProvisioningTokenCache(monitor, _fixture.CreateClientAuthentication(monitor), NullLogger<AdminTokenCache>.Instance);
    }

    private async Task<string?> NewTokenAsync(string clientId, string secret, string realm = "master")
    {
        using var client = _fixture.CreateHttpClient();
        var response = await client.PostAsync($"{_fixture.BaseUrl}/realms/{realm}/protocol/openid-connect/token",
            new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["grant_type"] = "client_credentials",
                ["client_id"] = clientId,
                ["client_secret"] = secret
            }));
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("access_token").GetString();
    }

    private HttpClient Authorized(string token)
    {
        var client = _fixture.CreateHttpClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    /// <summary>The service account's realm roles, and its client roles as <c>{client}/{role}</c>.</summary>
    private async Task<(List<string> RealmRoles, List<string> ClientRoles)> RoleMappingsAsync(string clientId)
    {
        using var client = Authorized(await _fixture.GetAdminTokenAsync());
        var userId = await ServiceAccountUserIdAsync(client, clientId);
        var mappings = await client.GetFromJsonAsync<JsonElement>($"{_fixture.BaseUrl}/admin/realms/master/users/{userId}/role-mappings");

        var realmRoles = mappings.TryGetProperty("realmMappings", out var realm)
            ? realm.EnumerateArray().Select(r => r.GetProperty("name").GetString()!).ToList()
            : [];
        var clientRoles = mappings.TryGetProperty("clientMappings", out var clients)
            ? clients.EnumerateObject()
                .SelectMany(c => c.Value.GetProperty("mappings").EnumerateArray().Select(r => $"{c.Name}/{r.GetProperty("name").GetString()}"))
                .ToList()
            : [];
        return (realmRoles, clientRoles);
    }

    private async Task GrantAsync(string clientId, string realmRole, (string Client, string Role) clientRole)
    {
        using var client = Authorized(await _fixture.GetAdminTokenAsync());
        var userId = await ServiceAccountUserIdAsync(client, clientId);
        var baseUrl = $"{_fixture.BaseUrl}/admin/realms/master";

        var role = await client.GetFromJsonAsync<JsonElement>($"{baseUrl}/roles/{realmRole}");
        (await client.PostAsJsonAsync($"{baseUrl}/users/{userId}/role-mappings/realm", new[] { role })).EnsureSuccessStatusCode();

        var target = (await client.GetFromJsonAsync<JsonElement[]>($"{baseUrl}/clients?clientId={clientRole.Client}"))![0];
        var targetId = target.GetProperty("id").GetString();
        var targetRole = await client.GetFromJsonAsync<JsonElement>($"{baseUrl}/clients/{targetId}/roles/{clientRole.Role}");
        (await client.PostAsJsonAsync($"{baseUrl}/users/{userId}/role-mappings/clients/{targetId}", new[] { targetRole }))
            .EnsureSuccessStatusCode();
    }

    private async Task<string> ServiceAccountUserIdAsync(HttpClient client, string clientId)
    {
        var baseUrl = $"{_fixture.BaseUrl}/admin/realms/master";
        var found = (await client.GetFromJsonAsync<JsonElement[]>($"{baseUrl}/clients?clientId={clientId}"))![0];
        var user = await client.GetFromJsonAsync<JsonElement>($"{baseUrl}/clients/{found.GetProperty("id").GetString()}/service-account-user");
        return user.GetProperty("id").GetString()!;
    }
}
