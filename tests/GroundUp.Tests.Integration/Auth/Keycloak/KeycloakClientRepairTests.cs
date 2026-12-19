using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using FluentAssertions;
using GroundUp.Auth.Core;
using GroundUp.Auth.Core.Enums;
using GroundUp.Auth.Keycloak;
using GroundUp.Auth.Services.ClientKeys;
using GroundUp.Core.Dtos.Setup;
using GroundUp.Core.Scopes;
using GroundUp.Services.Setup.Keycloak;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace GroundUp.Tests.Integration.Auth.Keycloak;

/// <summary>
/// GU-143 task 8.4 against a real Keycloak (26.3): after setup, a System Admin repairs the Keycloak clients with a master
/// admin's sign-in (<c>POST /api/system/client-keys/repair</c>), as the setup step <c>keycloak-bootstrap</c> would. Clients
/// whose keys were changed behind the API's back (G2) get the current keys and the API signs in again; the provisioning
/// client gets a new key on request (D10); wrong credentials and other callers change nothing.
/// </summary>
[Collection("Keycloak")]
[Trait("Category", "Integration")]
public sealed class KeycloakClientRepairTests : IClassFixture<KeycloakSetupApiFactory>, IAsyncLifetime
{
    private const string AppClientId = "repair-app";
    private const string RepairPath = "/api/system/client-keys/repair";

    private readonly KeycloakFixture _keycloak;
    private readonly KeycloakSetupApiFactory _factory;
    private readonly string _realm = $"repair-{Guid.NewGuid():N}"[..20];
    private HttpClient _api = null!;

    public KeycloakClientRepairTests(KeycloakFixture keycloak, KeycloakSetupApiFactory factory)
    {
        _keycloak = keycloak;
        _factory = factory;
    }

    public async Task InitializeAsync()
    {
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

        _factory.TimeProvider.SetUtcNow(DateTimeOffset.UtcNow);
        _api = _factory.CreateClient();

        // Setup as an operator runs it, then the System Admin's session
        using var setup = _factory.CreateClient();
        setup.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", KeycloakSetupApiFactory.BootstrapToken);
        (await setup.PostAsJsonAsync("/setup/app-identity", new SetAppIdentityRequest("Repair Test", "example.test"))).EnsureSuccessStatusCode();
        (await setup.PostAsJsonAsync("/setup/identity-provider", new SetIdentityProviderRequest(_keycloak.BaseUrl, _keycloak.BaseUrl, _realm, AppClientId)))
            .EnsureSuccessStatusCode();
        var bootstrap = await setup.PostAsJsonAsync("/setup/keycloak-bootstrap",
            new KeycloakBootstrapRequest(KeycloakFixture.AdminUsername, KeycloakFixture.AdminPassword));
        bootstrap.StatusCode.Should().Be(HttpStatusCode.OK, await bootstrap.Content.ReadAsStringAsync());
    }

    public async Task DisposeAsync()
    {
        _api.Dispose();
        using var admin = Authorized(await _keycloak.GetAdminTokenAsync());
        await admin.DeleteAsync($"{_keycloak.BaseUrl}/admin/realms/{_realm}");
    }

    [Fact]
    public async Task Repair_ClientsChangedBehindTheApisBack_GetTheCurrentKeys_AndTheApiSignsInAgain()
    {
        // G2: say the database was restored from an older backup, or someone changed the clients in the console
        await PutForeignKeyAsync(_realm, KeycloakSetupApiFactory.TestAdminClientId);
        await PutForeignKeyAsync(_realm, AppClientId);
        (await SignInAsAdminClientAsync()).IsInvalidClient.Should().BeTrue("the admin client no longer carries the API's key");

        var response = await RepairAsync(new { masterAdminUsername = KeycloakFixture.AdminUsername, masterAdminPassword = KeycloakFixture.AdminPassword });

        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        var published = await PublishedKidsAsync(ClientKeyPurpose.KeycloakClients);
        (await KidsOnAsync(_realm, KeycloakSetupApiFactory.TestAdminClientId)).Should().BeEquivalentTo(published);
        (await KidsOnAsync(_realm, AppClientId)).Should().BeEquivalentTo(published);
        (await SignInAsAdminClientAsync()).Status.Should().Be(HttpStatusCode.OK);
        (await response.Content.ReadAsStringAsync()).Should().NotContain(KeycloakFixture.AdminPassword);
    }

    [Fact]
    public async Task Repair_ReplaceProvisioningKeyImmediately_LeavesOnlyTheNewKeyOnTheProvisioningClient()
    {
        var before = await ActiveProvisioningKidAsync();

        var response = await RepairAsync(new
        {
            masterAdminUsername = KeycloakFixture.AdminUsername,
            masterAdminPassword = KeycloakFixture.AdminPassword,
            replaceProvisioningKey = true,
            immediately = true
        });

        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        var after = await ActiveProvisioningKidAsync();
        after.Should().NotBe(before);
        (await KidsOnAsync(KeycloakAdminHttpClient.MasterRealm, _factory.ProvisioningClientId)).Should().BeEquivalentTo([after]);
        await using var db = _factory.CreateAuthDbContext();
        (await db.ClientKeys.SingleAsync(k => k.Kid == before)).Status.Should().Be(ClientKeyStatus.Retired);
    }

    [Fact]
    public async Task Repair_WrongMasterPassword_IsRefused_AndChangesNothing()
    {
        await PutForeignKeyAsync(_realm, AppClientId);
        var keysBefore = await KeyStatesAsync();

        var response = await RepairAsync(new { masterAdminUsername = KeycloakFixture.AdminUsername, masterAdminPassword = "not-the-password" });

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ErrorCodeAsync(response)).Should().Be("KEYCLOAK_CREDENTIALS_REJECTED");
        (await KeyStatesAsync()).Should().BeEquivalentTo(keysBefore);
        (await KidsOnAsync(_realm, AppClientId)).Should().BeEquivalentTo(["foreign"], "the client was not touched");
    }

    [Fact]
    public async Task Repair_NotASystemAdmin_Forbidden()
    {
        var userId = Guid.NewGuid();
        await using (var db = _factory.CreateAuthDbContext())
        {
            db.Users.Add(new GroundUp.Auth.Core.Entities.User { Id = userId, ExternalUserId = $"kc-{userId:N}", Email = $"{userId:N}@example.com", DisplayName = "Not an admin", IsActive = true });
            await db.SaveChangesAsync();
        }

        using var request = new HttpRequestMessage(HttpMethod.Post, RepairPath)
        {
            Content = JsonContent.Create(new { masterAdminUsername = KeycloakFixture.AdminUsername, masterAdminPassword = KeycloakFixture.AdminPassword })
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _factory.GenerateTestToken(userId));
        var response = await _api.SendAsync(request);

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await ErrorCodeAsync(response)).Should().Be(AuthErrorCodes.SystemAdminRequired);
    }

    [Fact]
    public async Task Repair_ImmediatelyWithoutReplacing_BadRequest()
    {
        var response = await RepairAsync(new
        {
            masterAdminUsername = KeycloakFixture.AdminUsername,
            masterAdminPassword = KeycloakFixture.AdminPassword,
            immediately = true
        });

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    private string? _adminToken;

    private async Task<HttpResponseMessage> RepairAsync(object body)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, RepairPath) { Content = JsonContent.Create(body) };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", await SystemAdminTokenAsync());
        return await _api.SendAsync(request);
    }

    private async Task<string> SystemAdminTokenAsync()
    {
        if (_adminToken is not null)
        {
            return _adminToken;
        }

        var userId = Guid.NewGuid();
        await using var db = _factory.CreateAuthDbContext();
        db.Users.Add(new GroundUp.Auth.Core.Entities.User { Id = userId, ExternalUserId = $"kc-{userId:N}", Email = $"{userId:N}@example.com", DisplayName = "Sam", IsActive = true });
        var systemAdmin = await db.Roles.Where(r => r.IsBuiltIn && r.Name == AuthRoleNames.SystemAdmin).Select(r => r.Id).SingleAsync();
        db.Memberships.Add(GroundUp.Tests.Integration.Scopes.TestLevels.Membership(userId, ScopeIds.System));
        db.UserRoles.Add(GroundUp.Tests.Integration.Scopes.TestLevels.Assignment(userId, systemAdmin, ScopeIds.System));
        await db.SaveChangesAsync();
        return _adminToken = _factory.GenerateTestToken(userId);
    }

    /// <summary>Client credentials as the admin client, with the API's own signer.</summary>
    private async Task<TokenResponse> SignInAsAdminClientAsync()
    {
        var signer = _factory.Services.GetRequiredService<IClientAssertionSigner>();
        signer.Invalidate(ClientKeyPurpose.KeycloakClients);
        var assertion = await signer.CreateAsync(
            ClientKeyPurpose.KeycloakClients, KeycloakSetupApiFactory.TestAdminClientId, await ClientAssertions.IssuerAsync(_keycloak, _realm));
        assertion.Success.Should().BeTrue(assertion.Message);
        return await ClientAssertions.PostTokenAsync(_keycloak, _realm, ClientAssertions.ClientCredentials(KeycloakSetupApiFactory.TestAdminClientId, assertion.Data!));
    }

    /// <summary>Replaces a client's keys with one the API does not have, as a person in the console might.</summary>
    private async Task PutForeignKeyAsync(string realm, string clientId)
    {
        using var other = ClientKeyMaterial.Generate(ClientKeyAlgorithms.ES256);
        var foreign = ClientKeyMaterial.PublicJwk(other, ClientKeyAlgorithms.ES256) with { Kid = "foreign" };
        using var admin = Authorized(await _keycloak.GetAdminTokenAsync());
        var found = await admin.GetFromJsonAsync<JsonArray>($"{_keycloak.BaseUrl}/admin/realms/{realm}/clients?clientId={clientId}");
        var client = found![0]!.AsObject();
        KeycloakClientKeys.Apply(client, [foreign]);
        (await admin.PutAsJsonAsync($"{_keycloak.BaseUrl}/admin/realms/{realm}/clients/{client["id"]!.GetValue<string>()}", client)).EnsureSuccessStatusCode();
    }

    private async Task<IReadOnlySet<string>> KidsOnAsync(string realm, string clientId)
    {
        using var admin = Authorized(await _keycloak.GetAdminTokenAsync());
        var found = await admin.GetFromJsonAsync<JsonArray>($"{_keycloak.BaseUrl}/admin/realms/{realm}/clients?clientId={clientId}");
        return KeycloakClientKeys.ReadKids(found![0]!.AsObject());
    }

    private async Task<HashSet<string>> PublishedKidsAsync(ClientKeyPurpose purpose)
    {
        await using var db = _factory.CreateAuthDbContext();
        return (await db.ClientKeys.AsNoTracking()
                .Where(k => k.Purpose == purpose && (k.Status == ClientKeyStatus.New || k.Status == ClientKeyStatus.Active || k.Status == ClientKeyStatus.Retiring))
                .Select(k => k.Kid).ToListAsync())
            .ToHashSet(StringComparer.Ordinal);
    }

    private async Task<string> ActiveProvisioningKidAsync()
    {
        await using var db = _factory.CreateAuthDbContext();
        return await db.ClientKeys.Where(k => k.Purpose == ClientKeyPurpose.Provisioning && k.Status == ClientKeyStatus.Active).Select(k => k.Kid).SingleAsync();
    }

    private async Task<List<(string Kid, ClientKeyStatus Status)>> KeyStatesAsync()
    {
        await using var db = _factory.CreateAuthDbContext();
        return (await db.ClientKeys.AsNoTracking().ToListAsync()).Select(k => (k.Kid, k.Status)).ToList();
    }

    private static async Task<string?> ErrorCodeAsync(HttpResponseMessage response)
        => (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("errorCode").GetString();

    private HttpClient Authorized(string token)
    {
        var client = _keycloak.CreateHttpClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }
}
