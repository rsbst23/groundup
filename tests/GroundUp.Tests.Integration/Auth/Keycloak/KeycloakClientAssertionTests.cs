using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using FluentAssertions;
using GroundUp.Auth.Core;
using GroundUp.Auth.Core.Dtos;
using GroundUp.Auth.Keycloak;
using GroundUp.Auth.Services.ClientKeys;

namespace GroundUp.Tests.Integration.Auth.Keycloak;

/// <summary>
/// GU-143 task 6.1 against a real Keycloak (26.3): a client set up as GroundUp sets up its clients (signed JWT, public
/// keys inline, no signing algorithm pinned) accepts an assertion signed with a key it carries, in either algorithm,
/// and refuses everything else: a key it does not carry, a key just removed from it, no assertion, <c>alg: none</c>,
/// an HMAC made with its public key, an assertion sent twice, and a client secret (design §6.2, §11, G6, G16).
/// </summary>
[Collection("Keycloak")]
[Trait("Category", "Integration")]
public sealed class KeycloakClientAssertionTests : IDisposable
{
    private const string Realm = KeycloakFixture.TestRealmName;

    private readonly KeycloakFixture _fixture;
    private readonly AsymmetricAlgorithm _es256 = ClientKeyMaterial.Generate(ClientKeyAlgorithms.ES256);
    private readonly AsymmetricAlgorithm _ps256 = ClientKeyMaterial.Generate(ClientKeyAlgorithms.PS256);
    private readonly JsonWebKeyDto _es256Jwk;
    private readonly JsonWebKeyDto _ps256Jwk;

    public KeycloakClientAssertionTests(KeycloakFixture fixture)
    {
        _fixture = fixture;
        _es256Jwk = ClientKeyMaterial.PublicJwk(_es256, ClientKeyAlgorithms.ES256) with { Kid = ClientKeyMaterial.NewKid() };
        _ps256Jwk = ClientKeyMaterial.PublicJwk(_ps256, ClientKeyAlgorithms.PS256) with { Kid = ClientKeyMaterial.NewKid() };
    }

    public void Dispose()
    {
        _es256.Dispose();
        _ps256.Dispose();
    }

    [Theory]
    [InlineData(ClientKeyAlgorithms.ES256)]
    [InlineData(ClientKeyAlgorithms.PS256)]
    public async Task ClientCredentials_PublishedKey_IsAccepted(string algorithm)
    {
        // Both keys at once, as during a switch of algorithm: either signs in
        var clientId = await CreateClientAsync(_es256Jwk, _ps256Jwk);
        var (key, jwk) = algorithm == ClientKeyAlgorithms.ES256 ? (_es256, _es256Jwk) : (_ps256, _ps256Jwk);

        var response = await SendAsync(clientId, ClientAssertions.Signed(key, algorithm, jwk.Kid!, clientId, await AudienceAsync()));

        response.Status.Should().Be(HttpStatusCode.OK, response.ToString());
        JsonDocument.Parse(response.Body).RootElement.GetProperty("access_token").GetString().Should().NotBeNullOrEmpty();
    }

    [Fact]
    public async Task ClientCredentials_KeyTheClientDoesNotCarry_IsRefused()
    {
        var clientId = await CreateClientAsync(_es256Jwk);
        using var other = ClientKeyMaterial.Generate(ClientKeyAlgorithms.ES256);

        var response = await SendAsync(clientId, ClientAssertions.Signed(other, ClientKeyAlgorithms.ES256, ClientKeyMaterial.NewKid(), clientId, await AudienceAsync()));

        response.IsInvalidClient.Should().BeTrue(response.ToString());
    }

    [Fact]
    public async Task ClientCredentials_KeyTheClientCarriesUnderAnotherKeysKid_IsRefused()
    {
        // The kid of a published key does not help a key that is not published
        var clientId = await CreateClientAsync(_es256Jwk);
        using var other = ClientKeyMaterial.Generate(ClientKeyAlgorithms.ES256);

        var response = await SendAsync(clientId, ClientAssertions.Signed(other, ClientKeyAlgorithms.ES256, _es256Jwk.Kid!, clientId, await AudienceAsync()));

        response.IsInvalidClient.Should().BeTrue(response.ToString());
    }

    [Fact]
    public async Task ClientCredentials_KeyRemovedFromTheClient_IsRefusedAtOnce_AndTheKeyLeftIsAccepted()
    {
        // A Retired key: the rotation removes it from every client (step d); Keycloak keeps no copy
        var clientId = await CreateClientAsync(_es256Jwk, _ps256Jwk);
        var audience = await AudienceAsync();
        (await SendAsync(clientId, ClientAssertions.Signed(_es256, ClientKeyAlgorithms.ES256, _es256Jwk.Kid!, clientId, audience)))
            .Status.Should().Be(HttpStatusCode.OK);

        await PublishAsync(clientId, _ps256Jwk);

        var removed = await SendAsync(clientId, ClientAssertions.Signed(_es256, ClientKeyAlgorithms.ES256, _es256Jwk.Kid!, clientId, audience));
        removed.IsInvalidClient.Should().BeTrue(removed.ToString());
        var left = await SendAsync(clientId, ClientAssertions.Signed(_ps256, ClientKeyAlgorithms.PS256, _ps256Jwk.Kid!, clientId, audience));
        left.Status.Should().Be(HttpStatusCode.OK, left.ToString());
    }

    [Fact]
    public async Task ClientCredentials_NoAssertion_IsRefused()
    {
        var clientId = await CreateClientAsync(_es256Jwk);

        var response = await ClientAssertions.PostTokenAsync(_fixture, Realm, new Dictionary<string, string>
        {
            ["grant_type"] = "client_credentials",
            ["client_id"] = clientId
        });

        response.IsInvalidClient.Should().BeTrue(response.ToString());
    }

    [Fact]
    public async Task ClientCredentials_AlgNone_IsRefused()
    {
        var clientId = await CreateClientAsync(_es256Jwk);

        var response = await SendAsync(clientId, ClientAssertions.Unsigned(_es256Jwk.Kid!, clientId, await AudienceAsync()));

        response.IsInvalidClient.Should().BeTrue(response.ToString());
    }

    [Fact]
    public async Task ClientCredentials_Hs256WithThePublicKeyAsTheSecret_IsRefused()
    {
        // The algorithm-confusion attack: an HMAC keyed with what anyone can read from the client
        var clientId = await CreateClientAsync(_es256Jwk);
        var secret = Encoding.UTF8.GetBytes(PublishedClientKeys.ToJwksDocument([_es256Jwk]));

        var response = await SendAsync(clientId, ClientAssertions.Hs256(secret, _es256Jwk.Kid!, clientId, await AudienceAsync()));

        response.IsInvalidClient.Should().BeTrue(response.ToString());
    }

    [Fact]
    public async Task ClientCredentials_SameAssertionTwice_SecondIsRefused()
    {
        // Why every retry signs a new assertion (G6)
        var clientId = await CreateClientAsync(_es256Jwk);
        var assertion = ClientAssertions.Signed(_es256, ClientKeyAlgorithms.ES256, _es256Jwk.Kid!, clientId, await AudienceAsync());

        var first = await SendAsync(clientId, assertion);
        var second = await SendAsync(clientId, assertion);

        first.Status.Should().Be(HttpStatusCode.OK, first.ToString());
        second.IsInvalidClient.Should().BeTrue(second.ToString());
    }

    [Fact]
    public async Task ClientCredentials_ClientSecret_IsRefused()
    {
        // No client secret works, whatever is sent: the client has none to compare with (G16)
        var clientId = await CreateClientAsync(_es256Jwk);

        var response = await ClientAssertions.PostTokenAsync(_fixture, Realm, new Dictionary<string, string>
        {
            ["grant_type"] = "client_credentials",
            ["client_id"] = clientId,
            ["client_secret"] = "any-secret"
        });

        response.IsInvalidClient.Should().BeTrue(response.ToString());
    }

    private Task<TokenResponse> SendAsync(string clientId, string assertion)
        => ClientAssertions.PostTokenAsync(_fixture, Realm, ClientAssertions.ClientCredentials(clientId, assertion));

    private Task<string> AudienceAsync() => ClientAssertions.IssuerAsync(_fixture, Realm);

    /// <summary>A service-account client in the test realm carrying <paramref name="keys"/>, as GroundUp configures its clients.</summary>
    private async Task<string> CreateClientAsync(params JsonWebKeyDto[] keys)
    {
        var clientId = $"assert-{Guid.NewGuid():N}"[..24];
        using var client = await AdminAsync();
        (await client.PostAsJsonAsync($"{_fixture.BaseUrl}/admin/realms/{Realm}/clients", new
        {
            clientId,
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
                ["jwks.string"] = KeycloakClientKeys.ToJwks(keys)
            }
        })).EnsureSuccessStatusCode();
        return clientId;
    }

    /// <summary>Replaces the client's keys with <paramref name="keys"/>, as the rotation's publisher does.</summary>
    private async Task PublishAsync(string clientId, params JsonWebKeyDto[] keys)
    {
        using var client = await AdminAsync();
        var found = await client.GetFromJsonAsync<JsonArray>($"{_fixture.BaseUrl}/admin/realms/{Realm}/clients?clientId={clientId}");
        var representation = found![0]!.AsObject();
        KeycloakClientKeys.Apply(representation, keys);
        (await client.PutAsJsonAsync($"{_fixture.BaseUrl}/admin/realms/{Realm}/clients/{representation["id"]!.GetValue<string>()}", representation))
            .EnsureSuccessStatusCode();
    }

    private async Task<HttpClient> AdminAsync()
    {
        var client = _fixture.CreateHttpClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", await _fixture.GetAdminTokenAsync());
        return client;
    }
}
