using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using GroundUp.Auth.Keycloak;
using GroundUp.Auth.Services.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using Testcontainers.Keycloak;

namespace GroundUp.Tests.Integration.Auth.Keycloak;

/// <summary>
/// Shared xUnit fixture that starts a Keycloak container for integration testing.
/// Creates the groundup realm via the Admin REST API after startup.
/// </summary>
public sealed class KeycloakFixture : IAsyncLifetime
{
    private readonly KeycloakContainer _container;

    /// <summary>Admin username for the master realm.</summary>
    public const string AdminUsername = "admin";

    /// <summary>Admin password for the master realm.</summary>
    public const string AdminPassword = "admin";

    /// <summary>The default test realm name.</summary>
    public const string TestRealmName = "groundup";

    /// <summary>The default app client ID within the test realm: confidential, authenticating with <see cref="Signer"/>'s key (GU-143).</summary>
    public const string AppClientId = "groundup-app";

    /// <summary>
    /// A public client in the test realm with the password grant, for tests that only need a user's token from
    /// Keycloak (GroundUp's own clients authenticate with signed JWTs, GU-143).
    /// </summary>
    public const string TestCliClientId = "groundup-test-cli";

    /// <summary>GroundUp's admin client in the master realm: a service account with Keycloak's admin roles, signing in with <see cref="Signer"/>'s key.</summary>
    public const string AdminClientId = "groundup-admin";

    /// <summary>The test key every GroundUp client in the container authenticates with (GU-143), for both purposes.</summary>
    public FixtureClientKeySigner Signer { get; } = new();

    /// <summary>
    /// The exact redirect URI registered on the app client, used by the authorization-code tests.
    /// Keycloak allows a wildcard only at the end of a redirect URI, so a pattern such as
    /// <c>http://localhost:*/auth/callback</c> matches nothing. Nothing listens on this address:
    /// the tests read the code from the redirect's Location header.
    /// </summary>
    public const string AppRedirectUri = "http://localhost:5000/auth/callback";

    public KeycloakFixture()
    {
        // Use the Testcontainers.Keycloak builder — it handles port, health check, and startup
        // Keep in step with the image in docker-compose.keycloak.yml so tests run against the dev version
        _container = new KeycloakBuilder()
            .WithImage("quay.io/keycloak/keycloak:26.3")
            .Build();
    }

    /// <summary>
    /// The base URL of the running Keycloak container (e.g., http://localhost:{port}).
    /// </summary>
    public string BaseUrl => _container.GetBaseAddress().TrimEnd('/');

    /// <summary>
    /// Creates a <see cref="KeycloakOptions"/> configured to point at the test container.
    /// The admin client is registered in the master realm with full admin privileges.
    /// </summary>
    public KeycloakOptions CreateOptions() => new()
    {
        InternalBaseUrl = BaseUrl,
        PublicBaseUrl = BaseUrl,
        SharedRealmName = "master",  // Admin token comes from master realm
        AdminClientId = AdminClientId,
        AppClientId = AppClientId
    };

    /// <summary>
    /// Creates options pointing at the test realm (for IdP service tests that operate within a realm).
    /// </summary>
    public KeycloakOptions CreateRealmOptions() => new()
    {
        InternalBaseUrl = BaseUrl,
        PublicBaseUrl = BaseUrl,
        SharedRealmName = TestRealmName,
        AdminClientId = AdminClientId,
        AppClientId = AppClientId
    };

    /// <summary>
    /// Creates an <see cref="IOptionsMonitor{KeycloakOptions}"/> wrapping master realm options (for admin operations).
    /// </summary>
    public IOptionsMonitor<KeycloakOptions> CreateOptionsMonitor()
    {
        var monitor = Substitute.For<IOptionsMonitor<KeycloakOptions>>();
        monitor.CurrentValue.Returns(CreateOptions());
        monitor.OnChange(Arg.Any<Action<KeycloakOptions, string>>())
            .Returns(Substitute.For<IDisposable>());
        return monitor;
    }

    /// <summary>
    /// Creates an <see cref="IOptionsMonitor{KeycloakOptions}"/> wrapping test realm options (for IdP service tests).
    /// </summary>
    public IOptionsMonitor<KeycloakOptions> CreateRealmOptionsMonitor()
    {
        var monitor = Substitute.For<IOptionsMonitor<KeycloakOptions>>();
        monitor.CurrentValue.Returns(CreateRealmOptions());
        monitor.OnChange(Arg.Any<Action<KeycloakOptions, string>>())
            .Returns(Substitute.For<IDisposable>());
        return monitor;
    }

    /// <summary>
    /// Creates an HttpClient pointing at the Keycloak container.
    /// </summary>
    public HttpClient CreateHttpClient() => new()
    {
        BaseAddress = new Uri(BaseUrl),
        Timeout = TimeSpan.FromSeconds(30)
    };

    /// <summary>
    /// Creates an <see cref="IHttpClientFactory"/> that returns clients pointing at the container.
    /// </summary>
    public IHttpClientFactory CreateHttpClientFactory()
    {
        var factory = Substitute.For<IHttpClientFactory>();
        factory.CreateClient("KeycloakIdp").Returns(_ => CreateHttpClient());
        factory.CreateClient("KeycloakAdmin").Returns(_ => CreateHttpClient());
        return factory;
    }

    /// <summary>
    /// Creates a fully configured <see cref="AdminTokenCache"/> for integration tests.
    /// </summary>
    internal AdminTokenCache CreateAdminTokenCache()
    {
        var monitor = CreateOptionsMonitor();
        return new AdminTokenCache(monitor, CreateClientAuthentication(monitor), NullLogger<AdminTokenCache>.Instance);
    }

    /// <summary>The API's client authentication against the container, signing with <see cref="Signer"/> (GU-143).</summary>
    internal KeycloakClientAuthentication CreateClientAuthentication(IOptionsMonitor<KeycloakOptions> monitor)
    {
        var factory = CreateHttpClientFactory();
        return new KeycloakClientAuthentication(
            factory, monitor, Signer, new KeycloakIssuerCache(factory, monitor, NullLogger<KeycloakIssuerCache>.Instance),
            NullLogger<KeycloakClientAuthentication>.Instance);
    }

    /// <summary>
    /// Makes <paramref name="clientId"/> in <paramref name="realm"/> a confidential client that authenticates with signed
    /// JWTs against <see cref="Signer"/>'s key, as the setup wizard and the rotation do (GU-143).
    /// </summary>
    internal async Task UseSignedJwtAsync(string realm, string clientId)
    {
        using var client = CreateHttpClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", await GetAdminTokenAsync());
        var found = await client.GetFromJsonAsync<JsonArray>($"{BaseUrl}/admin/realms/{realm}/clients?clientId={Uri.EscapeDataString(clientId)}");
        var representation = found![0]!.AsObject();
        KeycloakClientKeys.Apply(representation, [Signer.Jwk]);
        (await client.PutAsJsonAsync($"{BaseUrl}/admin/realms/{realm}/clients/{representation["id"]!.GetValue<string>()}", representation))
            .EnsureSuccessStatusCode();
    }

    /// <summary>
    /// Acquires an admin token for direct API calls in test setup.
    /// </summary>
    public async Task<string> GetAdminTokenAsync()
    {
        using var client = CreateHttpClient();
        var tokenUrl = $"{BaseUrl}/realms/master/protocol/openid-connect/token";

        // admin-cli stays as Keycloak ships it (public): the fixture's own administration, not GroundUp's client
        var formData = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = "password",
            ["client_id"] = "admin-cli",
            ["username"] = AdminUsername,
            ["password"] = AdminPassword
        });

        var response = await client.PostAsync(tokenUrl, formData);
        response.EnsureSuccessStatusCode();

        var json = await response.Content.ReadFromJsonAsync<JsonElement>();
        return json.GetProperty("access_token").GetString()!;
    }

    public async Task InitializeAsync()
    {
        // The KeycloakBuilder handles the wait strategy internally (waits for HTTP 200 on /health/ready)
        await _container.StartAsync();

        // After container is ready, create the test realm via Admin REST API
        await CreateTestRealmAsync();
    }

    public async Task DisposeAsync()
    {
        await _container.DisposeAsync();
    }

    /// <summary>
    /// Creates the groundup test realm with the app client and admin service account via the Admin REST API.
    /// More reliable than file-based realm import which can have path issues in containers.
    /// </summary>
    private async Task CreateTestRealmAsync()
    {
        var adminToken = await GetAdminTokenAsync();

        using var client = CreateHttpClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        // Create the realm with all verification disabled for testing
        var realmBody = new
        {
            realm = TestRealmName,
            enabled = true,
            // Registration on, as in the dev realm: the invitation tests open the real registration page
            registrationAllowed = true,
            loginWithEmailAllowed = true,
            duplicateEmailsAllowed = false,
            verifyEmail = false,
            requiredActions = Array.Empty<object>(),
            defaultDefaultClientScopes = new[] { "web-origins", "acr", "roles", "profile", "email" }
        };

        var createRealmResponse = await client.PostAsJsonAsync($"{BaseUrl}/admin/realms", realmBody);
        createRealmResponse.EnsureSuccessStatusCode();

        // The groundup-app client as GroundUp configures it (GU-143): confidential, PKCE, signed-JWT authentication,
        // every authorization request pushed first (PAR)
        var appClientBody = new
        {
            clientId = AppClientId,
            enabled = true,
            publicClient = false,
            clientAuthenticatorType = KeycloakClientKeys.SignedJwtAuthenticator,
            standardFlowEnabled = true,
            directAccessGrantsEnabled = false,
            redirectUris = new[] { AppRedirectUri },
            webOrigins = new[] { "https://localhost:*", "http://localhost:*" },
            attributes = new Dictionary<string, string>
            {
                ["pkce.code.challenge.method"] = "S256",
                [KeycloakClientKeys.RequirePushedAuthorizationAttribute] = "true",
                ["use.jwks.url"] = "false",
                ["use.jwks.string"] = "true",
                ["jwks.string"] = KeycloakClientKeys.ToJwks([Signer.Jwk])
            }
        };

        var createAppClientResponse = await client.PostAsJsonAsync(
            $"{BaseUrl}/admin/realms/{TestRealmName}/clients", appClientBody);
        createAppClientResponse.EnsureSuccessStatusCode();

        // A public client with the password grant, for tests that only need a user's token
        (await client.PostAsJsonAsync($"{BaseUrl}/admin/realms/{TestRealmName}/clients", new
        {
            clientId = TestCliClientId,
            enabled = true,
            publicClient = true,
            standardFlowEnabled = false,
            directAccessGrantsEnabled = true
        })).EnsureSuccessStatusCode();

        // GroundUp's admin client in the master realm: a service account with the admin user's roles, signing in with
        // the test key (admin-cli stays public for the fixture's own administration)
        (await client.PostAsJsonAsync($"{BaseUrl}/admin/realms/master/clients", new
        {
            clientId = AdminClientId,
            enabled = true,
            publicClient = false,
            clientAuthenticatorType = KeycloakClientKeys.SignedJwtAuthenticator,
            serviceAccountsEnabled = true,
            standardFlowEnabled = false,
            directAccessGrantsEnabled = false,
            attributes = new Dictionary<string, string>
            {
                ["use.jwks.url"] = "false",
                ["use.jwks.string"] = "true",
                ["jwks.string"] = KeycloakClientKeys.ToJwks([Signer.Jwk])
            }
        })).EnsureSuccessStatusCode();
        var adminClients = await client.GetFromJsonAsync<JsonElement[]>(
            $"{BaseUrl}/admin/realms/master/clients?clientId={AdminClientId}");
        var adminClientInternalId = adminClients![0].GetProperty("id").GetString()!;

        // Get the service account user for the admin client and assign admin roles
        var serviceAccountUser = await client.GetFromJsonAsync<JsonElement>(
            $"{BaseUrl}/admin/realms/master/clients/{adminClientInternalId}/service-account-user");
        var serviceAccountUserId = serviceAccountUser!.GetProperty("id").GetString()!;

        // Assign the master realm's "admin" realm role to the service account
        // AND the master-realm client's admin role for full cross-realm management
        var adminRealmRoles = await client.GetFromJsonAsync<JsonElement[]>(
            $"{BaseUrl}/admin/realms/master/roles");
        
        var rolesToAssign = new List<object>();
        
        foreach (var role in adminRealmRoles!)
        {
            var roleName = role.GetProperty("name").GetString();
            if (roleName == "admin" || roleName == "create-realm")
            {
                rolesToAssign.Add(new
                {
                    id = role.GetProperty("id").GetString(),
                    name = roleName
                });
            }
        }

        if (rolesToAssign.Count > 0)
        {
            var assignResponse = await client.PostAsJsonAsync(
                $"{BaseUrl}/admin/realms/master/users/{serviceAccountUserId}/role-mappings/realm",
                rolesToAssign);
            assignResponse.EnsureSuccessStatusCode();
        }

        // Also assign ALL client roles from the master-realm client
        // This is what the built-in admin user has and is required for managing other realms
        var masterRealmClients = await client.GetFromJsonAsync<JsonElement[]>(
            $"{BaseUrl}/admin/realms/master/clients?clientId=master-realm");
        
        if (masterRealmClients is { Length: > 0 })
        {
            var masterRealmClientId = masterRealmClients[0].GetProperty("id").GetString()!;
            
            // Get all available client roles
            var clientRoles = await client.GetFromJsonAsync<JsonElement[]>(
                $"{BaseUrl}/admin/realms/master/clients/{masterRealmClientId}/roles");
            
            if (clientRoles is { Length: > 0 })
            {
                var clientRolesToAssign = clientRoles.Select(r => new
                {
                    id = r.GetProperty("id").GetString(),
                    name = r.GetProperty("name").GetString()
                }).ToList();

                var clientRoleResponse = await client.PostAsJsonAsync(
                    $"{BaseUrl}/admin/realms/master/users/{serviceAccountUserId}/role-mappings/clients/{masterRealmClientId}",
                    clientRolesToAssign);
                clientRoleResponse.EnsureSuccessStatusCode();
            }
        }
    }

    /// <summary>
    /// Finds the realm.json file by walking up from the test binary directory.
    /// Kept for potential future use.
    /// </summary>
    private static string FindRealmJsonPath()
    {
        var dir = AppContext.BaseDirectory;

        while (dir is not null)
        {
            var candidate = Path.Combine(dir, "keycloak", "realm.json");
            if (File.Exists(candidate))
            {
                return candidate;
            }

            dir = Directory.GetParent(dir)?.FullName;
        }

        throw new FileNotFoundException(
            "Could not find keycloak/realm.json relative to the test binary directory.");
    }
}

/// <summary>
/// xUnit collection definition that shares a single <see cref="KeycloakFixture"/>
/// across all test classes in the "Keycloak" collection.
/// </summary>
[CollectionDefinition("Keycloak")]
public sealed class KeycloakCollection : ICollectionFixture<KeycloakFixture>
{
}
