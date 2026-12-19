using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using FluentAssertions;
using GroundUp.Auth.Core.Abstractions;
using GroundUp.Auth.Core.Dtos;
using GroundUp.Auth.Core.Enums;
using GroundUp.Auth.Keycloak;
using GroundUp.Auth.Services.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;

namespace GroundUp.Tests.Unit.Auth.Keycloak;

/// <summary>
/// GU-143 design §6.2: the targets (the shared realm's admin and app clients, each enterprise realm's app client);
/// reading which kids a client accepts (none unless it authenticates with signed JWTs against inline keys); a missing
/// realm or client; publishing puts the whole client back with signed-JWT authentication and the keys; the shared
/// realm's clients use the admin token, an enterprise realm's the provisioning token.
/// </summary>
public sealed class KeycloakClientKeyPublisherTests
{
    private static readonly JsonWebKeyDto Key = new("EC", "kid-new", "ES256", Crv: "P-256", X: "x", Y: "y");
    private readonly AdminApi _api = new();
    private readonly KeycloakOptions _options = new()
    {
        InternalBaseUrl = "http://keycloak:8080",
        SharedRealmName = "shared",
        AdminClientId = "shared-admin",
        AppClientId = "app",
        ProvisioningClientId = "provisioning"
    };

    [Fact]
    public async Task ListTargetsAsync_TheSharedRealmsClients_AndEachEnterpriseRealmsAppClient()
    {
        var targets = await Create().ListTargetsAsync(["org-1"]);

        targets.Should().Equal(
            new ClientKeyTarget("shared", "shared-admin", false),
            new ClientKeyTarget("shared", "app", false),
            new ClientKeyTarget("org-1", "app", true));
    }

    [Fact]
    public void IsConfigured_NeedsTheAdminAndAppClients()
    {
        Create().IsConfigured.Should().BeTrue();
        _options.AdminClientId = "";
        Create().IsConfigured.Should().BeFalse();
    }

    [Fact]
    public async Task ReadAsync_ASignedJwtClient_ReturnsItsKids()
    {
        _api.Client("shared", "app", Client(authenticator: "client-jwt", jwks: """{"keys":[{"kid":"a"},{"kid":"b"}]}"""));

        var state = (await Create().ReadAsync(new ClientKeyTarget("shared", "app", false))).Data!;

        state.Presence.Should().Be(ClientKeyTargetPresence.Present);
        state.Kids.Should().BeEquivalentTo(["a", "b"]);
    }

    [Fact]
    public async Task ReadAsync_AClientStillOnASecret_CarriesNothing()
    {
        _api.Client("shared", "app", Client(authenticator: "client-secret", jwks: """{"keys":[{"kid":"a"}]}"""));

        (await Create().ReadAsync(new ClientKeyTarget("shared", "app", false))).Data!.Kids.Should().BeEmpty();
    }

    [Fact]
    public async Task ReadAsync_MissingRealm_AndMissingClient()
    {
        var publisher = Create();

        (await publisher.ReadAsync(new ClientKeyTarget("gone", "app", true))).Data!.Presence.Should().Be(ClientKeyTargetPresence.RealmMissing);
        _api.Realm("org-2");
        (await publisher.ReadAsync(new ClientKeyTarget("org-2", "app", true))).Data!.Presence.Should().Be(ClientKeyTargetPresence.ClientMissing);
    }

    [Fact]
    public async Task PublishAsync_PutsTheWholeClientBack_WithSignedJwtAndTheKeys()
    {
        _api.Client("shared", "app", Client(authenticator: "client-secret", jwks: null, extra: ("redirectUris", new JsonArray("http://x/cb"))));

        var result = await Create().PublishAsync(new ClientKeyTarget("shared", "app", false), [Key]);

        result.Success.Should().BeTrue(result.Message);
        var (url, token, body) = _api.Puts.Single();
        url.Should().Be("http://keycloak:8080/admin/realms/shared/clients/internal-app");
        token.Should().Be("admin-token");
        body["clientAuthenticatorType"]!.GetValue<string>().Should().Be("client-jwt");
        body["publicClient"]!.GetValue<bool>().Should().BeFalse();
        body["redirectUris"]!.AsArray().Should().ContainSingle("the rest of the client is kept");
        KeycloakClientKeys.ReadKids(body).Should().BeEquivalentTo(["kid-new"]);
        body["attributes"]![KeycloakClientKeys.RequirePushedAuthorizationAttribute]!.GetValue<string>()
            .Should().Be("true", "an app client keeps requiring PAR");
    }

    [Fact]
    public async Task PublishAsync_TheAdminClient_LeavesPushedAuthorizationAlone()
    {
        // The admin client signs in with client credentials only: it has no authorization requests to push
        _api.Client("shared", "shared-admin", Client(authenticator: "client-jwt", jwks: """{"keys":[]}"""));

        await Create().PublishAsync(new ClientKeyTarget("shared", "shared-admin", false), [Key]);

        _api.Puts.Single().Body["attributes"]!.AsObject()
            .ContainsKey(KeycloakClientKeys.RequirePushedAuthorizationAttribute).Should().BeFalse();
    }

    [Fact]
    public async Task PublishAsync_AnEnterpriseRealm_UsesTheProvisioningToken()
    {
        _api.Client("org-1", "app", Client(authenticator: "client-jwt", jwks: """{"keys":[]}"""));

        await Create().PublishAsync(new ClientKeyTarget("org-1", "app", true), [Key]);

        _api.Puts.Single().Token.Should().Be("provisioning-token");
        _api.Gets.Should().OnlyContain(g => g.Token == "provisioning-token");
    }

    [Fact]
    public async Task PublishAsync_ClientMissing_Fails()
    {
        _api.Realm("org-2");

        (await Create().PublishAsync(new ClientKeyTarget("org-2", "app", true), [Key])).Success.Should().BeFalse();
        _api.Puts.Should().BeEmpty();
    }

    private static JsonObject Client(string authenticator, string? jwks, (string Name, JsonNode Value)? extra = null)
    {
        var attributes = new JsonObject { ["use.jwks.string"] = jwks is null ? "false" : "true" };
        if (jwks is not null)
        {
            attributes["jwks.string"] = jwks;
        }

        var client = new JsonObject { ["clientId"] = "app", ["clientAuthenticatorType"] = authenticator, ["attributes"] = attributes };
        if (extra is { } e)
        {
            client[e.Name] = e.Value;
        }

        return client;
    }

    private KeycloakClientKeyPublisher Create()
    {
        var options = Substitute.For<IOptionsMonitor<KeycloakOptions>>();
        options.CurrentValue.Returns(_options);
        options.OnChange(Arg.Any<Action<KeycloakOptions, string?>>()).Returns(Substitute.For<IDisposable>());
        var factory = Substitute.For<IHttpClientFactory>();
        factory.CreateClient(Arg.Any<string>()).Returns(_ => new HttpClient(_api, disposeHandler: false));
        var authentication = TestClientAuthentication.Create(factory, options);
        return new KeycloakClientKeyPublisher(
            factory, options,
            new AdminTokenCache(options, authentication, NullLogger<AdminTokenCache>.Instance),
            new ProvisioningTokenCache(options, authentication, NullLogger<AdminTokenCache>.Instance),
            NullLogger<KeycloakClientKeyPublisher>.Instance);
    }

    /// <summary>Keycloak's token endpoints and the client part of its admin API, in memory.</summary>
    private sealed class AdminApi : HttpMessageHandler
    {
        private readonly Dictionary<string, List<JsonObject>> _realms = new(StringComparer.Ordinal);

        public List<(string Url, string? Token)> Gets { get; } = [];

        public List<(string Url, string? Token, JsonObject Body)> Puts { get; } = [];

        public void Realm(string realm) => _realms.TryAdd(realm, []);

        public void Client(string realm, string clientId, JsonObject client)
        {
            Realm(realm);
            client["id"] = $"internal-{clientId}";
            _realms[realm].Add(client);
        }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var path = request.RequestUri!.AbsolutePath;
            if (path.EndsWith("/protocol/openid-connect/token", StringComparison.Ordinal))
            {
                var token = path.Contains("/realms/master/", StringComparison.Ordinal) ? "provisioning-token" : "admin-token";
                return Json(HttpStatusCode.OK, $$"""{"access_token":"{{token}}","expires_in":300}""");
            }

            var bearer = request.Headers.Authorization?.Parameter;
            var realm = path.Split('/')[3];
            if (request.Method == HttpMethod.Get)
            {
                Gets.Add((request.RequestUri.ToString(), bearer));
                return _realms.TryGetValue(realm, out var clients)
                    ? Json(HttpStatusCode.OK, new JsonArray(clients.Select(c => (JsonNode)c.DeepClone()).ToArray()).ToJsonString())
                    : Json(HttpStatusCode.NotFound, """{"error":"Realm not found."}""");
            }

            Puts.Add((request.RequestUri.ToString(), bearer, JsonNode.Parse(await request.Content!.ReadAsStringAsync(cancellationToken))!.AsObject()));
            return new HttpResponseMessage(HttpStatusCode.NoContent);
        }

        private static HttpResponseMessage Json(HttpStatusCode status, string body)
            => new(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
    }
}
