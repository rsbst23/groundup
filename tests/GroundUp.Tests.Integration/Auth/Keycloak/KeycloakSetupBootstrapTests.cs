using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using FluentAssertions;
using GroundUp.Auth.Core.Entities;
using GroundUp.Auth.Core.Enums;
using GroundUp.Auth.Keycloak;
using GroundUp.Auth.Services.ClientKeys;
using GroundUp.Core.Dtos.Setup;
using GroundUp.Core.Entities.Settings;
using GroundUp.Services.Setup.Keycloak;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace GroundUp.Tests.Integration.Auth.Keycloak;

/// <summary>
/// GU-143 task 6.3: the setup wizard's <c>keycloak-bootstrap</c> step, through the test host's setup endpoints, against
/// a real Keycloak (26.3). It configures the shared realm's admin and app clients and the master realm's provisioning
/// client for signed JWTs with the API's keys (read back from Keycloak and compared with the keys table), the API then
/// signs in as each, a second run changes nothing, and <c>replaceProvisioningKey</c> (with or without
/// <c>immediately</c>) gives the provisioning client a new key (design §9, D10).
/// </summary>
[Collection("Keycloak")]
[Trait("Category", "Integration")]
public sealed class KeycloakSetupBootstrapTests : IClassFixture<KeycloakSetupApiFactory>, IAsyncLifetime
{
    private const string AppClientId = "setup-app";

    private readonly KeycloakFixture _keycloak;
    private readonly KeycloakSetupApiFactory _factory;
    private readonly string _realm = $"setup-{Guid.NewGuid():N}"[..20];
    private HttpClient _setup = null!;

    public KeycloakSetupBootstrapTests(KeycloakFixture keycloak, KeycloakSetupApiFactory factory)
    {
        _keycloak = keycloak;
        _factory = factory;
    }

    public async Task InitializeAsync()
    {
        // The shared realm and its app client as an operator creates them before setup (a public client, GU-107)
        using (var admin = Authorized(await _keycloak.GetAdminTokenAsync()))
        {
            (await admin.PostAsJsonAsync($"{_keycloak.BaseUrl}/admin/realms", new { realm = _realm, enabled = true })).EnsureSuccessStatusCode();
            (await admin.PostAsJsonAsync($"{_keycloak.BaseUrl}/admin/realms/{_realm}/clients", new
            {
                clientId = AppClientId,
                enabled = true,
                publicClient = true,
                standardFlowEnabled = true,
                redirectUris = new[] { KeycloakFixture.AppRedirectUri }
            })).EnsureSuccessStatusCode();
        }

        // The signer stamps assertions with the host's clock
        _factory.TimeProvider.SetUtcNow(DateTimeOffset.UtcNow);

        _setup = _factory.CreateClient();
        _setup.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", KeycloakSetupApiFactory.BootstrapToken);
        (await _setup.PostAsJsonAsync("/setup/app-identity", new SetAppIdentityRequest("Keycloak Setup Test", "example.test")))
            .StatusCode.Should().Be(HttpStatusCode.OK);
        (await _setup.PostAsJsonAsync("/setup/identity-provider", new SetIdentityProviderRequest(_keycloak.BaseUrl, _keycloak.BaseUrl, _realm, AppClientId)))
            .StatusCode.Should().Be(HttpStatusCode.OK);
    }

    public async Task DisposeAsync()
    {
        _setup.Dispose();
        using var admin = Authorized(await _keycloak.GetAdminTokenAsync());
        await admin.DeleteAsync($"{_keycloak.BaseUrl}/admin/realms/{_realm}");
    }

    [Fact]
    public async Task KeycloakBootstrap_ConfiguresAllThreeClients_AndTheApiSignsInAsEach()
    {
        await BootstrapAsync();

        var clients = await PublishedKidsAsync(ClientKeyPurpose.KeycloakClients);
        var provisioning = await PublishedKidsAsync(ClientKeyPurpose.Provisioning);
        clients.Should().ContainSingle();
        provisioning.Should().NotBeEmpty().And.NotIntersectWith(clients, "the provisioning client has its own key");
        (await ReadClientAsync(_realm, KeycloakSetupApiFactory.TestAdminClientId)).Should().BeEquivalentTo(SignedJwt(clients));
        (await ReadClientAsync(_realm, AppClientId)).Should().BeEquivalentTo(SignedJwt(clients));
        (await ReadClientAsync(KeycloakAdminHttpClient.MasterRealm, _factory.ProvisioningClientId)).Should().BeEquivalentTo(SignedJwt(provisioning));
        (await RequiresPushedAuthorizationAsync(_realm, AppClientId)).Should().BeTrue("every sign-in goes through PAR (GU-143 task 7)");
        (await RequiresPushedAuthorizationAsync(_realm, KeycloakSetupApiFactory.TestAdminClientId)).Should().BeFalse("the admin client makes no authorization requests");

        (await SignInAsync(ClientKeyPurpose.KeycloakClients, _realm, KeycloakSetupApiFactory.TestAdminClientId)).Status
            .Should().Be(HttpStatusCode.OK);
        (await SignInAsync(ClientKeyPurpose.Provisioning, KeycloakAdminHttpClient.MasterRealm, _factory.ProvisioningClientId)).Status
            .Should().Be(HttpStatusCode.OK);
        var app = await SignInAsync(ClientKeyPurpose.KeycloakClients, _realm, AppClientId);
        app.Error.Should().Be("invalid_grant", $"the app client accepts the API and refuses only the made-up code: {app}");

        // No client secret is kept anywhere
        await using var db = _factory.CreateAppDbContext();
        (await db.Set<SettingDefinition>().AnyAsync(d => d.Key.Contains("client-secret"))).Should().BeFalse();
    }

    [Fact]
    public async Task KeycloakBootstrap_SecondRun_ChangesNothing()
    {
        await BootstrapAsync();
        var keys = await KeysAsync();
        var carried = await CarriedAsync();

        await BootstrapAsync();

        (await KeysAsync()).Should().BeEquivalentTo(keys, o => o.Including(k => k.Id).Including(k => k.Kid).Including(k => k.Status));
        (await CarriedAsync()).Should().BeEquivalentTo(carried);
    }

    [Fact]
    public async Task KeycloakBootstrap_ReplaceProvisioningKey_AddsTheNewKey_AndWithImmediatelyRemovesTheOld()
    {
        await BootstrapAsync();
        var first = await ActiveProvisioningKidAsync();
        var clientKeys = await PublishedKidsAsync(ClientKeyPurpose.KeycloakClients);

        // The old key stays on the client until the next run, so an instance still signing with it is not refused
        await BootstrapAsync(replaceProvisioningKey: true);
        var second = await ActiveProvisioningKidAsync();
        second.Should().NotBe(first);
        (await ReadClientAsync(KeycloakAdminHttpClient.MasterRealm, _factory.ProvisioningClientId)).Kids
            .Should().Contain([first, second]);
        (await StatusAsync(first)).Should().Be(ClientKeyStatus.Retiring);
        (await SignInAsync(ClientKeyPurpose.Provisioning, KeycloakAdminHttpClient.MasterRealm, _factory.ProvisioningClientId)).Status
            .Should().Be(HttpStatusCode.OK);

        // A compromised key: replaced and removed in one run
        await BootstrapAsync(replaceProvisioningKey: true, immediately: true);
        var third = await ActiveProvisioningKidAsync();
        third.Should().NotBe(second);
        (await ReadClientAsync(KeycloakAdminHttpClient.MasterRealm, _factory.ProvisioningClientId)).Kids.Should().BeEquivalentTo([third]);
        (await StatusAsync(first)).Should().Be(ClientKeyStatus.Retired);
        (await StatusAsync(second)).Should().Be(ClientKeyStatus.Retired);
        (await SignInAsync(ClientKeyPurpose.Provisioning, KeycloakAdminHttpClient.MasterRealm, _factory.ProvisioningClientId)).Status
            .Should().Be(HttpStatusCode.OK);

        // The other clients' key is not touched
        (await PublishedKidsAsync(ClientKeyPurpose.KeycloakClients)).Should().BeEquivalentTo(clientKeys);
        (await ReadClientAsync(_realm, AppClientId)).Kids.Should().BeEquivalentTo(clientKeys);
    }

    /// <summary>How a client authenticates, as read from Keycloak.</summary>
    private sealed record ClientAuthentication(string? Authenticator, bool PublicClient, string? UseJwksString, IReadOnlySet<string> Kids);

    private static ClientAuthentication SignedJwt(IEnumerable<string> kids)
        => new(KeycloakClientKeys.SignedJwtAuthenticator, false, "true", kids.ToHashSet(StringComparer.Ordinal));

    private async Task BootstrapAsync(bool replaceProvisioningKey = false, bool immediately = false)
    {
        var response = await _setup.PostAsJsonAsync("/setup/keycloak-bootstrap", new KeycloakBootstrapRequest(
            KeycloakFixture.AdminUsername, KeycloakFixture.AdminPassword, replaceProvisioningKey, immediately));
        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
    }

    private async Task<TokenResponse> SignInAsync(ClientKeyPurpose purpose, string realm, string clientId)
    {
        var signer = _factory.Services.GetRequiredService<IClientAssertionSigner>();
        var assertion = await signer.CreateAsync(purpose, clientId, await ClientAssertions.IssuerAsync(_keycloak, realm));
        assertion.Success.Should().BeTrue(assertion.Message);
        return await ClientAssertions.PostTokenAsync(_keycloak, realm, purpose == ClientKeyPurpose.Provisioning || clientId != AppClientId
            ? ClientAssertions.ClientCredentials(clientId, assertion.Data!)
            : ClientAssertions.UnknownCode(clientId, assertion.Data!));
    }

    private async Task<ClientAuthentication> ReadClientAsync(string realm, string clientId)
    {
        using var admin = Authorized(await _keycloak.GetAdminTokenAsync());
        var found = await admin.GetFromJsonAsync<JsonArray>($"{_keycloak.BaseUrl}/admin/realms/{realm}/clients?clientId={clientId}");
        var client = found![0]!.AsObject();
        return new ClientAuthentication(
            client["clientAuthenticatorType"]?.GetValue<string>(),
            client["publicClient"]!.GetValue<bool>(),
            client["attributes"]?["use.jwks.string"]?.GetValue<string>(),
            KeycloakClientKeys.ReadKids(client));
    }

    private async Task<bool> RequiresPushedAuthorizationAsync(string realm, string clientId)
    {
        using var admin = Authorized(await _keycloak.GetAdminTokenAsync());
        var found = await admin.GetFromJsonAsync<JsonArray>($"{_keycloak.BaseUrl}/admin/realms/{realm}/clients?clientId={clientId}");
        return found![0]!["attributes"]?[KeycloakAdminHttpClient.RequirePushedAuthorizationAttribute]?.GetValue<string>() == "true";
    }

    private async Task<Dictionary<string, ClientAuthentication>> CarriedAsync() => new()
    {
        ["admin"] = await ReadClientAsync(_realm, KeycloakSetupApiFactory.TestAdminClientId),
        ["app"] = await ReadClientAsync(_realm, AppClientId),
        ["provisioning"] = await ReadClientAsync(KeycloakAdminHttpClient.MasterRealm, _factory.ProvisioningClientId)
    };

    private async Task<List<ClientKey>> KeysAsync()
    {
        await using var db = _factory.CreateAuthDbContext();
        return await db.ClientKeys.AsNoTracking().ToListAsync();
    }

    private async Task<HashSet<string>> PublishedKidsAsync(ClientKeyPurpose purpose)
        => (await KeysAsync())
            .Where(k => k.Purpose == purpose && k.Status is ClientKeyStatus.New or ClientKeyStatus.Active or ClientKeyStatus.Retiring)
            .Select(k => k.Kid)
            .ToHashSet(StringComparer.Ordinal);

    private async Task<string> ActiveProvisioningKidAsync()
        => (await KeysAsync()).Single(k => k.Purpose == ClientKeyPurpose.Provisioning && k.Status == ClientKeyStatus.Active).Kid;

    private async Task<ClientKeyStatus> StatusAsync(string kid) => (await KeysAsync()).Single(k => k.Kid == kid).Status;

    private HttpClient Authorized(string token)
    {
        var client = _keycloak.CreateHttpClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }
}
