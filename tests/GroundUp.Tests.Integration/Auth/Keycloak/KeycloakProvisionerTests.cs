using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using GroundUp.Auth.Core;
using GroundUp.Auth.Core.Dtos;
using GroundUp.Auth.Keycloak;
using GroundUp.Auth.Services.Configuration;
using GroundUp.Services.Setup.Keycloak;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;

namespace GroundUp.Tests.Integration.Auth.Keycloak;

/// <summary>
/// GU-69 task 3 against a real Keycloak (26.3): an enterprise realm and its app client are created with every default
/// of Requirements 4 and 5 (read back through the admin API), the shared realm's SMTP settings are copied without its
/// password (G2), retries after success count as success (G4), settings round-trip, deletes are idempotent, and the
/// provisioner refuses any realm that is not an enterprise realm.
/// <para>A stand-in shared realm with its own admin client and an authenticated SMTP server plays the shared realm.</para>
/// </summary>
[Collection("Keycloak")]
[Trait("Category", "Integration")]
public sealed class KeycloakProvisionerTests : IAsyncLifetime
{
    private static readonly EnterpriseRealmSettings Settings = new(15, new RealmSessionSpec(900, 28800, 900));
    private AppClientSpec Client => new(
        "project-tracker-app",
        ["http://acme.localhost:5173/auth/callback"],
        ["http://acme.localhost:5173/"],
        ["http://acme.localhost:5173"],
        [_fixture.Signer.Jwk]);

    private readonly KeycloakFixture _fixture;
    private readonly string _sharedRealm = $"shared-{Guid.NewGuid():N}"[..20];
    private readonly List<string> _created = [];
    private KeycloakIdentityProviderProvisioner _sut = null!;
    private KeycloakIdentityProviderProvisioner _themedSut = null!;
    private ProvisioningTokenCache _provisioningCache = null!;
    private AdminTokenCache _sharedCache = null!;

    public KeycloakProvisionerTests(KeycloakFixture fixture) => _fixture = fixture;

    public async Task InitializeAsync()
    {
        var master = await _fixture.GetAdminTokenAsync();
        using var client = Authorized(master);

        // The stand-in shared realm, with SMTP that needs a password, and its admin client as the wizard makes it
        (await client.PostAsJsonAsync($"{_fixture.BaseUrl}/admin/realms", new
        {
            realm = _sharedRealm,
            enabled = true,
            smtpServer = new Dictionary<string, string>
            {
                ["host"] = "smtp.example.test", ["port"] = "587", ["from"] = "noreply@example.test",
                ["fromDisplayName"] = "Example", ["auth"] = "true", ["user"] = "mailer", ["password"] = "smtp-secret",
                ["starttls"] = "true", ["ssl"] = "false"
            }
        })).EnsureSuccessStatusCode();

        var admin = new KeycloakAdminHttpClient(_fixture.CreateHttpClient(), NullLogger<KeycloakAdminHttpClient>.Instance);
        var sharedAdminId = $"admin-{Guid.NewGuid():N}"[..20];
        var sharedAdmin = await admin.CreateServiceAccountClientAsync(_fixture.BaseUrl, _sharedRealm, master, sharedAdminId, default);
        await admin.AddServiceAccountRolesAsync(_fixture.BaseUrl, _sharedRealm, master, sharedAdmin.Id,
            KeycloakAdminHttpClient.RequiredRealmManagementRoles, default);
        // GU-143: both sign in with the API's key, as the setup wizard configures them
        await _fixture.UseSignedJwtAsync(_sharedRealm, sharedAdminId);

        var provisioningId = $"provisioning-{Guid.NewGuid():N}"[..28];
        await admin.EnsureProvisioningClientAsync(_fixture.BaseUrl, master, provisioningId, default);
        await _fixture.UseSignedJwtAsync("master", provisioningId);

        var options = new KeycloakOptions
        {
            InternalBaseUrl = _fixture.BaseUrl,
            PublicBaseUrl = _fixture.BaseUrl,
            SharedRealmName = _sharedRealm,
            AdminClientId = sharedAdminId,
            AppClientId = Client.ClientId,
            ProvisioningClientId = provisioningId
        };
        var monitor = Substitute.For<IOptionsMonitor<KeycloakOptions>>();
        monitor.CurrentValue.Returns(options);
        monitor.OnChange(Arg.Any<Action<KeycloakOptions, string?>>()).Returns(Substitute.For<IDisposable>());

        var factory = _fixture.CreateHttpClientFactory();
        var authentication = _fixture.CreateClientAuthentication(monitor);
        _provisioningCache = new ProvisioningTokenCache(monitor, authentication, NullLogger<AdminTokenCache>.Instance);
        _sharedCache = new AdminTokenCache(monitor, authentication, NullLogger<AdminTokenCache>.Instance);
        _sut = new KeycloakIdentityProviderProvisioner(
            factory, monitor, _provisioningCache, _sharedCache, NullLogger<KeycloakIdentityProviderProvisioner>.Instance,
            Options.Create(new AuthOptions()));
        // GU-167: the same, with a login theme set (Keycloak's built-in "keycloak" theme, which every Keycloak has)
        _themedSut = new KeycloakIdentityProviderProvisioner(
            factory, monitor, _provisioningCache, _sharedCache, NullLogger<KeycloakIdentityProviderProvisioner>.Instance,
            Options.Create(new AuthOptions { EnterpriseLoginTheme = "keycloak" }));
    }

    public async Task DisposeAsync()
    {
        using var client = Authorized(await _fixture.GetAdminTokenAsync());
        foreach (var realm in _created.Append(_sharedRealm))
        {
            await client.DeleteAsync($"{_fixture.BaseUrl}/admin/realms/{realm}");
        }

        _provisioningCache.Dispose();
        _sharedCache.Dispose();
    }

    [Fact]
    public async Task CreateRealmAsync_WithALoginTheme_TheRealmUsesIt_AndWithoutOne_KeycloaksOwn()
    {
        var themed = NewRealm();
        var plain = NewRealm();

        var themedResult = await _themedSut.CreateRealmAsync(new EnterpriseRealmSpec(themed, "Acme", Settings, SmtpPassword: "smtp-secret"));
        var plainResult = await _sut.CreateRealmAsync(new EnterpriseRealmSpec(plain, "Beta", Settings, SmtpPassword: "smtp-secret"));

        themedResult.Success.Should().BeTrue(themedResult.Message);
        plainResult.Success.Should().BeTrue(plainResult.Message);
        (await ReadAsync($"admin/realms/{themed}")).GetProperty("loginTheme").GetString().Should().Be("keycloak");
        var plainRealm = await ReadAsync($"admin/realms/{plain}");
        (plainRealm.TryGetProperty("loginTheme", out var theme) ? theme.GetString() : null).Should().BeNullOrEmpty();
    }

    [Fact]
    public async Task CreateRealmAsync_HasEveryDefault()
    {
        var realmName = NewRealm();

        var result = await _sut.CreateRealmAsync(new EnterpriseRealmSpec(realmName, "Acme", Settings, SmtpPassword: "smtp-secret"));

        result.Success.Should().BeTrue(result.Message);
        var realm = await ReadAsync($"admin/realms/{realmName}");
        realm.GetProperty("displayName").GetString().Should().Be("Acme");
        realm.GetProperty("enabled").GetBoolean().Should().BeTrue();
        realm.GetProperty("sslRequired").GetString().Should().Be("external");
        realm.GetProperty("registrationAllowed").GetBoolean().Should().BeTrue("open until the first admin accepts");
        realm.GetProperty("registrationEmailAsUsername").GetBoolean().Should().BeFalse();
        realm.GetProperty("loginWithEmailAllowed").GetBoolean().Should().BeTrue();
        realm.GetProperty("duplicateEmailsAllowed").GetBoolean().Should().BeFalse();
        realm.GetProperty("verifyEmail").GetBoolean().Should().BeTrue();
        realm.GetProperty("resetPasswordAllowed").GetBoolean().Should().BeTrue();
        realm.GetProperty("bruteForceProtected").GetBoolean().Should().BeTrue();
        realm.GetProperty("permanentLockout").GetBoolean().Should().BeFalse();
        realm.GetProperty("failureFactor").GetInt32().Should().Be(5);
        realm.GetProperty("waitIncrementSeconds").GetInt32().Should().Be(60);
        realm.GetProperty("maxFailureWaitSeconds").GetInt32().Should().Be(900);
        realm.GetProperty("passwordPolicy").GetString().Should().Be("length(15) and notUsername and notEmail and passwordHistory(5)");
        realm.GetProperty("ssoSessionIdleTimeout").GetInt32().Should().Be(900);
        realm.GetProperty("ssoSessionMaxLifespan").GetInt32().Should().Be(28800);
        realm.GetProperty("accessTokenLifespan").GetInt32().Should().Be(900);
        realm.GetProperty("revokeRefreshToken").GetBoolean().Should().BeTrue();
        realm.GetProperty("refreshTokenMaxReuse").GetInt32().Should().Be(0);

        var events = await ReadAsync($"admin/realms/{realmName}/events/config");
        events.GetProperty("eventsEnabled").GetBoolean().Should().BeTrue();
        events.GetProperty("eventsExpiration").GetInt64().Should().Be(KeycloakIdentityProviderProvisioner.EventsExpirationSeconds);
        events.GetProperty("adminEventsEnabled").GetBoolean().Should().BeTrue();
        events.GetProperty("adminEventsDetailsEnabled").GetBoolean().Should().BeTrue();

        // The shared realm's SMTP, with the password from the spec (Keycloak shows a set password masked)
        var smtp = realm.GetProperty("smtpServer");
        smtp.GetProperty("host").GetString().Should().Be("smtp.example.test");
        smtp.GetProperty("from").GetString().Should().Be("noreply@example.test");
        smtp.GetProperty("user").GetString().Should().Be("mailer");
        smtp.GetProperty("password").GetString().Should().Be("**********");

        // Signing keys: Keycloak's defaults, RS256
        var keys = await ReadAsync($"admin/realms/{realmName}/keys");
        keys.GetProperty("active").GetProperty("RS256").GetString().Should().NotBeNullOrEmpty();
    }

    [Fact]
    public async Task CreateRealmAsync_WithoutSmtpPassword_CopiesTheRestOnly()
    {
        var realmName = NewRealm();

        (await _sut.CreateRealmAsync(new EnterpriseRealmSpec(realmName, "Acme", Settings))).Success.Should().BeTrue();

        var smtp = (await ReadAsync($"admin/realms/{realmName}")).GetProperty("smtpServer");
        smtp.GetProperty("host").GetString().Should().Be("smtp.example.test");
        smtp.TryGetProperty("password", out _).Should().BeFalse("Keycloak never returns the shared realm's password, so none is copied");
    }

    [Fact]
    public async Task CreateRealmAsync_Retried_CountsAsCreated()
    {
        var realmName = NewRealm();
        var spec = new EnterpriseRealmSpec(realmName, "Acme", Settings);
        (await _sut.CreateRealmAsync(spec)).Success.Should().BeTrue();

        var again = await _sut.CreateRealmAsync(spec);

        again.Success.Should().BeTrue("the name is the organization's own, so an existing realm is this request's, retried");
    }

    [Fact]
    public async Task CreateAppClientAsync_HasEveryDefault_AndARetryCountsAsCreated()
    {
        var realmName = NewRealm();
        (await _sut.CreateRealmAsync(new EnterpriseRealmSpec(realmName, "Acme", Settings))).Success.Should().BeTrue();

        var result = await _sut.CreateAppClientAsync(realmName, Client);
        var again = await _sut.CreateAppClientAsync(realmName, Client);

        result.Success.Should().BeTrue(result.Message);
        again.Success.Should().BeTrue();
        var client = (await ReadArrayAsync($"admin/realms/{realmName}/clients?clientId={Client.ClientId}")).Should().ContainSingle().Subject;
        // GU-143: confidential, the API authenticating with its published keys
        client.GetProperty("publicClient").GetBoolean().Should().BeFalse();
        client.GetProperty("clientAuthenticatorType").GetString().Should().Be("client-jwt");
        client.GetProperty("standardFlowEnabled").GetBoolean().Should().BeTrue();
        client.GetProperty("implicitFlowEnabled").GetBoolean().Should().BeFalse();
        client.GetProperty("directAccessGrantsEnabled").GetBoolean().Should().BeFalse();
        client.GetProperty("serviceAccountsEnabled").GetBoolean().Should().BeFalse();
        client.GetProperty("redirectUris").EnumerateArray().Select(u => u.GetString()).Should().Equal(Client.RedirectUris);
        client.GetProperty("webOrigins").EnumerateArray().Select(u => u.GetString()).Should().Equal(Client.WebOrigins);
        var attributes = client.GetProperty("attributes");
        attributes.GetProperty("pkce.code.challenge.method").GetString().Should().Be("S256");
        attributes.GetProperty("post.logout.redirect.uris").GetString().Should().Be("http://acme.localhost:5173/");
        attributes.GetProperty("oauth2.device.authorization.grant.enabled").GetString().Should().Be("false");
        attributes.GetProperty("use.jwks.string").GetString().Should().Be("true");
        attributes.GetProperty("jwks.string").GetString().Should().Contain($"\"kid\":\"{_fixture.Signer.Jwk.Kid}\"");
    }

    [Fact]
    public async Task UpdateRealmSettingsAsync_ThenGetRealmSettingsAsync_RoundTrips()
    {
        var realmName = NewRealm();
        (await _sut.CreateRealmAsync(new EnterpriseRealmSpec(realmName, "Acme", Settings))).Success.Should().BeTrue();
        var changed = new EnterpriseRealmSettings(20, new RealmSessionSpec(600, 3600, 600));

        (await _sut.UpdateRealmSettingsAsync(realmName, changed)).Success.Should().BeTrue();
        var read = await _sut.GetRealmSettingsAsync(realmName);

        read.Data.Should().Be(changed);
        (await ReadAsync($"admin/realms/{realmName}")).GetProperty("displayName").GetString()
            .Should().Be("Acme", "fields the update does not carry are left as they were");
    }

    [Fact]
    public async Task SetRegistrationAllowedAsync_ClosesRegistration_LeavesTheRest_AndTwiceIsFine()
    {
        // GU-69 part 2: closed once the first admin has accepted
        var realmName = NewRealm();
        (await _sut.CreateRealmAsync(new EnterpriseRealmSpec(realmName, "Acme", Settings))).Success.Should().BeTrue();

        (await _sut.SetRegistrationAllowedAsync(realmName, false)).Success.Should().BeTrue();
        (await _sut.SetRegistrationAllowedAsync(realmName, false)).Success.Should().BeTrue();

        var realm = await ReadAsync($"admin/realms/{realmName}");
        realm.GetProperty("registrationAllowed").GetBoolean().Should().BeFalse();
        realm.GetProperty("verifyEmail").GetBoolean().Should().BeTrue("fields the update does not carry are left as they were");
        realm.GetProperty("passwordPolicy").GetString().Should().StartWith("length(15)");
        (await _sut.SetRegistrationAllowedAsync("master", false)).StatusCode.Should().Be(400, "only enterprise realms");
    }

    [Fact]
    public async Task CreateRealmAsync_KeepsKeycloaksFirstBrokerLogin_WhichLinksAnExistingAccountAfterConfirmation()
    {
        // GU-69 part 2, design §7: the first admin's password account and their company sign-in become one account
        var realmName = NewRealm();
        (await _sut.CreateRealmAsync(new EnterpriseRealmSpec(realmName, "Acme", Settings))).Success.Should().BeTrue();

        var realm = await ReadAsync($"admin/realms/{realmName}");
        realm.GetProperty("firstBrokerLoginFlow").GetString().Should().Be("first broker login");
        var executions = await ReadArrayAsync($"admin/realms/{realmName}/authentication/flows/first%20broker%20login/executions");
        executions.Select(e => e.TryGetProperty("providerId", out var p) ? p.GetString() : null)
            .Should().Contain("idp-confirm-link");
    }

    [Fact]
    public async Task IdentityProviderAdmin_CanManageIdentityProviders_AndNothingElse()
    {
        // GU-69 part 2, design §8 (R1): exactly these rights are enough for the provider pages, and no more
        var realmName = NewRealm();
        (await _sut.CreateRealmAsync(new EnterpriseRealmSpec(realmName, "Acme", Settings))).Success.Should().BeTrue();
        (await _sut.CreateAppClientAsync(realmName, Client)).Success.Should().BeTrue();
        var (userId, password) = await CreateRealmUserAsync(realmName, "tenant-admin");

        (await _sut.SetIdentityProviderAdminAsync(realmName, userId, true)).Success.Should().BeTrue();
        (await _sut.SetIdentityProviderAdminAsync(realmName, userId, true)).Success.Should().BeTrue("granting twice is fine");

        var access = await _sut.GetConsoleAccessAsync(realmName, includeOtherRights: true);
        access.Data!.IdentityProviderAdmins.Should().BeEquivalentTo([userId]);
        access.Data.PartialIdentityProviderAdmins.Should().BeEmpty();
        access.Data.OtherRights.Should().BeEmpty();

        using var asAdmin = Authorized(await RealmUserTokenAsync(realmName, "tenant-admin", password));
        var api = $"{_fixture.BaseUrl}/admin/realms/{realmName}";
        (await asAdmin.GetAsync($"{api}/identity-provider/instances")).StatusCode.Should().Be(System.Net.HttpStatusCode.OK);
        (await asAdmin.PostAsJsonAsync($"{api}/identity-provider/instances", new
        {
            alias = "corp",
            providerId = "oidc",
            enabled = true,
            config = new Dictionary<string, string>
            {
                ["authorizationUrl"] = "https://idp.example.test/auth",
                ["tokenUrl"] = "https://idp.example.test/token",
                ["clientId"] = "project-tracker",
                ["clientSecret"] = "secret",
                ["clientAuthMethod"] = "client_secret_post"
            }
        })).StatusCode.Should().Be(System.Net.HttpStatusCode.Created);
        (await asAdmin.GetAsync($"{api}")).StatusCode.Should().Be(System.Net.HttpStatusCode.OK, "the console shows the realm read-only");

        (await asAdmin.GetAsync($"{api}/clients")).StatusCode.Should().Be(System.Net.HttpStatusCode.Forbidden, "not the app client");
        (await asAdmin.PutAsJsonAsync($"{api}", new { registrationAllowed = true })).StatusCode
            .Should().Be(System.Net.HttpStatusCode.Forbidden, "not the realm's login rules");
        (await asAdmin.GetAsync($"{api}/users")).StatusCode.Should().Be(System.Net.HttpStatusCode.Forbidden, "not its users");
        // view-realm shows the realm's public key list; changing keys needs manage-realm
        (await asAdmin.PostAsJsonAsync($"{api}/components", new
        {
            name = "extra-key",
            providerId = "rsa-generated",
            providerType = "org.keycloak.keys.KeyProvider",
            config = new Dictionary<string, string[]> { ["priority"] = ["200"] }
        })).StatusCode.Should().Be(System.Net.HttpStatusCode.Forbidden, "not its keys");

        (await _sut.SetIdentityProviderAdminAsync(realmName, userId, false)).Success.Should().BeTrue();
        (await _sut.GetConsoleAccessAsync(realmName, includeOtherRights: false)).Data!.IdentityProviderAdmins.Should().BeEmpty();
    }

    [Fact]
    public async Task ConsoleAccess_FindsARightGroundUpDidNotGrant_AndRemoveConsoleRightRemovesIt()
    {
        var realmName = NewRealm();
        (await _sut.CreateRealmAsync(new EnterpriseRealmSpec(realmName, "Acme", Settings))).Success.Should().BeTrue();
        var (userId, _) = await CreateRealmUserAsync(realmName, "someone");
        await GrantWithMasterAsync(realmName, userId, "manage-clients");
        await GrantWithMasterAsync(realmName, userId, "realm-admin");

        var access = await _sut.GetConsoleAccessAsync(realmName, includeOtherRights: true);
        access.Data!.OtherRights.Should().ContainEquivalentOf(new RealmConsoleRight(userId, "manage-clients"));
        access.Data.OtherRights.Should().ContainEquivalentOf(new RealmConsoleRight(userId, "realm-admin"));
        (await _sut.GetConsoleAccessAsync(realmName, includeOtherRights: false)).Data!.OtherRights
            .Should().BeEmpty("other rights are read only when asked for");

        (await _sut.RemoveConsoleRightAsync(realmName, userId, "manage-clients")).Success.Should().BeTrue();
        (await _sut.RemoveConsoleRightAsync(realmName, userId, "manage-clients")).Success.Should().BeTrue("a right not held counts as removed");

        // Keycloak lets an admin unmap only roles it could hold itself: the provisioning client cannot remove realm-admin
        // (which includes impersonation). The daily check's warning is what reports it (design §8, R2)
        var realmAdmin = await _sut.RemoveConsoleRightAsync(realmName, userId, "realm-admin");
        realmAdmin.ErrorCode.Should().Be(AuthErrorCodes.IdpError);

        (await _sut.GetConsoleAccessAsync(realmName, includeOtherRights: true)).Data!.OtherRights
            .Should().BeEquivalentTo([new RealmConsoleRight(userId, "realm-admin")]);
    }

    [Fact]
    public async Task DeleteRealmAsync_DeletesIt_AndASecondDeleteIsDone()
    {
        var realmName = NewRealm();
        (await _sut.CreateRealmAsync(new EnterpriseRealmSpec(realmName, "Acme", Settings))).Success.Should().BeTrue();
        (await _sut.RealmExistsAsync(realmName)).Data.Should().BeTrue();

        (await _sut.DeleteRealmAsync(realmName)).Success.Should().BeTrue();
        (await _sut.DeleteRealmAsync(realmName)).Success.Should().BeTrue();

        (await _sut.RealmExistsAsync(realmName)).Data.Should().BeFalse();
    }

    [Theory]
    [InlineData("master", true)]
    [InlineData(KeycloakFixture.TestRealmName, true)]
    [InlineData("org-not-an-id", false)]
    public async Task EveryCall_RefusesARealmThatIsNotAnEnterpriseRealm(string realmName, bool exists)
    {
        (await _sut.DeleteRealmAsync(realmName)).StatusCode.Should().Be(400);
        (await _sut.UpdateRealmSettingsAsync(realmName, Settings)).StatusCode.Should().Be(400);
        (await _sut.CreateAppClientAsync(realmName, Client)).StatusCode.Should().Be(400);
        (await _sut.RealmExistsAsync(realmName)).StatusCode.Should().Be(400);
        if (exists)
        {
            (await ReadAsync($"admin/realms/{realmName}")).GetProperty("realm").GetString().Should().Be(realmName, "still there");
        }
    }

    private string NewRealm()
    {
        var name = EnterpriseRealmNames.For(Guid.NewGuid());
        _created.Add(name);
        return name;
    }

    /// <summary>A password account in the realm that can sign in at once (email verified, no required actions).</summary>
    private async Task<(string UserId, string Password)> CreateRealmUserAsync(string realmName, string username)
    {
        const string password = "Long-enough-password-1";
        using var client = Authorized(await _fixture.GetAdminTokenAsync());
        (await client.PostAsJsonAsync($"{_fixture.BaseUrl}/admin/realms/{realmName}/users", new
        {
            username,
            email = $"{username}@acme.example",
            emailVerified = true,
            enabled = true,
            firstName = "Test",
            lastName = "User",
            credentials = new[] { new { type = "password", value = password, temporary = false } }
        })).EnsureSuccessStatusCode();
        var users = await ReadArrayAsync($"admin/realms/{realmName}/users?username={username}&exact=true");
        return (users.Single().GetProperty("id").GetString()!, password);
    }

    /// <summary>The user's own token from the realm (admin-cli, password grant), as the realm's console signs in.</summary>
    private async Task<string> RealmUserTokenAsync(string realmName, string username, string password)
    {
        using var client = _fixture.CreateHttpClient();
        var response = await client.PostAsync($"{_fixture.BaseUrl}/realms/{realmName}/protocol/openid-connect/token",
            new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["grant_type"] = "password", ["client_id"] = "admin-cli", ["username"] = username, ["password"] = password
            }));
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("access_token").GetString()!;
    }

    private async Task GrantWithMasterAsync(string realmName, string userId, string role)
    {
        using var client = Authorized(await _fixture.GetAdminTokenAsync());
        var management = (await ReadArrayAsync($"admin/realms/{realmName}/clients?clientId=realm-management")).Single().GetProperty("id").GetString();
        var roleRep = await ReadAsync($"admin/realms/{realmName}/clients/{management}/roles/{role}");
        (await client.PostAsJsonAsync($"{_fixture.BaseUrl}/admin/realms/{realmName}/users/{userId}/role-mappings/clients/{management}",
            new[] { new { id = roleRep.GetProperty("id").GetString(), name = role } })).EnsureSuccessStatusCode();
    }

    private async Task<JsonElement> ReadAsync(string path)
    {
        using var client = Authorized(await _fixture.GetAdminTokenAsync());
        return await client.GetFromJsonAsync<JsonElement>($"{_fixture.BaseUrl}/{path}");
    }

    private async Task<JsonElement[]> ReadArrayAsync(string path)
    {
        using var client = Authorized(await _fixture.GetAdminTokenAsync());
        return (await client.GetFromJsonAsync<JsonElement[]>($"{_fixture.BaseUrl}/{path}"))!;
    }

    private HttpClient Authorized(string token)
    {
        var client = _fixture.CreateHttpClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }
}
