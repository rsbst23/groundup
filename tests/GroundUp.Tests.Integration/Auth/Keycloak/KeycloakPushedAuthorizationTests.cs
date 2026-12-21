using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using FluentAssertions;
using GroundUp.Auth.Core;
using GroundUp.Auth.Core.Dtos;
using GroundUp.Auth.Keycloak;
using GroundUp.Auth.Services.ClientKeys;
using GroundUp.Auth.Services.Configuration;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;

namespace GroundUp.Tests.Integration.Auth.Keycloak;

/// <summary>
/// GU-143 task 7 against a real Keycloak (26.3): the app client requires PAR. A request the API pushes with its signed
/// assertion comes back as a <c>request_uri</c> that opens the login page once; a request put in the URL instead is
/// refused; a push signed with a key the client does not carry fails as <c>IDP_ERROR</c> (design §10).
/// </summary>
[Collection("Keycloak")]
[Trait("Category", "Integration")]
public sealed class KeycloakPushedAuthorizationTests
{
    private readonly KeycloakFixture _fixture;

    public KeycloakPushedAuthorizationTests(KeycloakFixture fixture)
    {
        _fixture = fixture;
    }

    [Fact]
    public async Task Push_WithThePublishedKey_ReturnsARequestUriThatOpensTheLoginPageOnce()
    {
        var pushed = await CreateService(_fixture.CreateRealmOptionsMonitor())
            .PushAuthorizationRequestAsync(KeycloakFixture.TestRealmName, Request());

        pushed.Success.Should().BeTrue(pushed.Message);
        pushed.Data!.RequestUri.Should().StartWith("urn:ietf:params:oauth:request_uri:");
        pushed.Data.ExpiresInSeconds.Should().BePositive();

        using var browser = Browser();
        var url = AuthorizeUrl(new() { ["client_id"] = KeycloakFixture.AppClientId, ["request_uri"] = pushed.Data.RequestUri });
        var first = await FollowAsync(browser, url);
        first.Status.Should().Be(HttpStatusCode.OK);
        first.Page.Should().Contain("kc-form-login", "the pushed request opens the login page");

        var second = await FollowAsync(Browser(), url);
        second.Page.Should().NotContain("kc-form-login", "a request_uri is used once");
    }

    [Fact]
    public async Task PlainAuthorizationRequest_InTheUrl_IsRefused()
    {
        // Keycloak sends the browser back to the app with an error instead of showing its login page
        var url = AuthorizeUrl(Request().ToDictionary(p => p.Key, p => (string?)p.Value));

        using var response = await Browser().GetAsync(url);

        response.StatusCode.Should().Be(HttpStatusCode.Found);
        var location = response.Headers.Location!;
        location.GetLeftPart(UriPartial.Path).Should().Be(KeycloakFixture.AppRedirectUri);
        var query = QueryHelpers.ParseQuery(location.Query);
        query["error"].ToString().Should().Be("invalid_request");
        query.Should().NotContainKey("code");
    }

    [Fact]
    public async Task Push_PromptCreate_OpensRegistrationOnlyWhenTheUrlAlsoCarriesIt()
    {
        // Pins the Keycloak 26.3 behaviour AuthUrlBuilderService works around: a pushed prompt=create is ignored
        var service = CreateService(_fixture.CreateRealmOptionsMonitor());
        var signup = Request();
        signup["prompt"] = "create";

        var pushedOnly = await service.PushAuthorizationRequestAsync(KeycloakFixture.TestRealmName, signup);
        var withUrl = await service.PushAuthorizationRequestAsync(KeycloakFixture.TestRealmName, signup);

        (await FollowAsync(Browser(), AuthorizeUrl(new() { ["client_id"] = KeycloakFixture.AppClientId, ["request_uri"] = pushedOnly.Data!.RequestUri })))
            .Page.Should().NotContain("kc-register-form");
        (await FollowAsync(Browser(), AuthorizeUrl(new() { ["client_id"] = KeycloakFixture.AppClientId, ["request_uri"] = withUrl.Data!.RequestUri, ["prompt"] = "create" })))
            .Page.Should().Contain("kc-register-form");
    }

    [Fact]
    public async Task IdentityProviderHint_InTheUrl_SendsTheBrowserToThatProvider_AndAnUnknownAliasShowsTheLoginPage()
    {
        // GU-69 part 2, design R3: kc_idp_hint with PAR. AuthUrlBuilderService pushes the hint and puts it in the URL
        var alias = $"corp-{Guid.NewGuid():N}"[..16];
        await CreateIdentityProviderAsync(alias);
        try
        {
            var service = CreateService(_fixture.CreateRealmOptionsMonitor());
            var hinted = Request();
            hinted["kc_idp_hint"] = alias;

            var known = await service.PushAuthorizationRequestAsync(KeycloakFixture.TestRealmName, hinted);
            var toProvider = await LeavesKeycloakForAsync(AuthorizeUrl(new()
            {
                ["client_id"] = KeycloakFixture.AppClientId, ["request_uri"] = known.Data!.RequestUri, ["kc_idp_hint"] = alias
            }));
            // The realm hands the browser to its broker for that provider (the broker's own hop needs Keycloak's Secure session
            // cookie, which a plain-http test client does not send back, so the chain is followed up to it)
            toProvider.Should().Contain($"/realms/{KeycloakFixture.TestRealmName}/broker/{alias}/login", "the realm sends the browser to the company's provider");

            var pushedOnly = await service.PushAuthorizationRequestAsync(KeycloakFixture.TestRealmName, hinted);
            var fromThePush = await LeavesKeycloakForAsync(AuthorizeUrl(new()
            {
                ["client_id"] = KeycloakFixture.AppClientId, ["request_uri"] = pushedOnly.Data!.RequestUri
            }));
            // Pins Keycloak 26.3: like prompt=create, a pushed kc_idp_hint alone is ignored, hence the hint in the URL too
            fromThePush.Should().Contain("/protocol/openid-connect/auth", "the realm's own login page, not the provider");

            var unknownRequest = Request();
            unknownRequest["kc_idp_hint"] = "no-such-provider";
            var unknown = await service.PushAuthorizationRequestAsync(KeycloakFixture.TestRealmName, unknownRequest);
            var page = await FollowAsync(Browser(), AuthorizeUrl(new()
            {
                ["client_id"] = KeycloakFixture.AppClientId, ["request_uri"] = unknown.Data!.RequestUri, ["kc_idp_hint"] = "no-such-provider"
            }));
            page.Page.Should().Contain("kc-form-login", "an alias that names no provider falls back to the realm's own sign-in page");
        }
        finally
        {
            using var admin = _fixture.CreateHttpClient();
            admin.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", await _fixture.GetAdminTokenAsync());
            await admin.DeleteAsync($"{_fixture.BaseUrl}/admin/realms/{KeycloakFixture.TestRealmName}/identity-provider/instances/{alias}");
        }
    }

    [Fact]
    public async Task Push_SignedWithAKeyTheClientDoesNotCarry_IsAnIdpError()
    {
        // A client in the realm whose keys are not the API's: the push is refused, retried once with a new assertion,
        // and refused again
        var clientId = $"par-{Guid.NewGuid():N}"[..20];
        using var other = ClientKeyMaterial.Generate(ClientKeyAlgorithms.ES256);
        await CreateAppClientAsync(clientId, ClientKeyMaterial.PublicJwk(other, ClientKeyAlgorithms.ES256) with { Kid = ClientKeyMaterial.NewKid() });
        var signedBefore = _fixture.Signer.Signed;

        var pushed = await CreateService(_fixture.CreateRealmOptionsMonitor())
            .PushAuthorizationRequestAsync(KeycloakFixture.TestRealmName, Request(clientId));

        pushed.Success.Should().BeFalse();
        pushed.StatusCode.Should().Be(502);
        pushed.ErrorCode.Should().Be(AuthErrorCodes.IdpError);
        (_fixture.Signer.Signed - signedBefore).Should().Be(2, "the retry after invalid_client signs a new assertion");
    }

    [Fact]
    public async Task Push_KeycloakUnreachable_IsAnIdpError()
    {
        var options = _fixture.CreateRealmOptions();
        options.InternalBaseUrl = "http://127.0.0.1:9";
        var monitor = Substitute.For<IOptionsMonitor<KeycloakOptions>>();
        monitor.CurrentValue.Returns(options);

        var pushed = await CreateService(monitor).PushAuthorizationRequestAsync(KeycloakFixture.TestRealmName, Request());

        pushed.Success.Should().BeFalse();
        pushed.ErrorCode.Should().Be(AuthErrorCodes.IdpError);
    }

    private static Dictionary<string, string> Request(string clientId = KeycloakFixture.AppClientId) => new()
    {
        ["client_id"] = clientId,
        ["response_type"] = "code",
        ["scope"] = "openid email profile",
        ["redirect_uri"] = KeycloakFixture.AppRedirectUri,
        ["state"] = Guid.NewGuid().ToString("N"),
        ["nonce"] = Guid.NewGuid().ToString("N"),
        ["code_challenge"] = "E9Melhoa2OwvFrEMTJguCHaoeK1t8URWbuGJSstw-cM",
        ["code_challenge_method"] = "S256"
    };

    private string AuthorizeUrl(Dictionary<string, string?> query) => QueryHelpers.AddQueryString(
        $"{_fixture.BaseUrl}/realms/{KeycloakFixture.TestRealmName}/protocol/openid-connect/auth", query);

    private KeycloakIdentityProviderService CreateService(IOptionsMonitor<KeycloakOptions> monitor)
    {
        var factory = _fixture.CreateHttpClientFactory();
        return new KeycloakIdentityProviderService(
            factory, monitor, new JwksCache(factory), _fixture.CreateClientAuthentication(monitor),
            NullLogger<KeycloakIdentityProviderService>.Instance);
    }

    private async Task CreateAppClientAsync(string clientId, JsonWebKeyDto key)
    {
        using var client = _fixture.CreateHttpClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", await _fixture.GetAdminTokenAsync());
        (await client.PostAsJsonAsync($"{_fixture.BaseUrl}/admin/realms/{KeycloakFixture.TestRealmName}/clients", new
        {
            clientId,
            enabled = true,
            publicClient = false,
            clientAuthenticatorType = KeycloakClientKeys.SignedJwtAuthenticator,
            standardFlowEnabled = true,
            redirectUris = new[] { KeycloakFixture.AppRedirectUri },
            attributes = new Dictionary<string, string>
            {
                ["pkce.code.challenge.method"] = "S256",
                [KeycloakClientKeys.RequirePushedAuthorizationAttribute] = "true",
                ["use.jwks.url"] = "false",
                ["use.jwks.string"] = "true",
                ["jwks.string"] = KeycloakClientKeys.ToJwks([key])
            }
        })).EnsureSuccessStatusCode();
    }

    private static HttpClient Browser() => new(new HttpClientHandler { AllowAutoRedirect = false });

    /// <summary>An OpenID Connect identity provider in the test realm whose endpoints are on a host that is never called.</summary>
    private async Task CreateIdentityProviderAsync(string alias)
    {
        using var client = _fixture.CreateHttpClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", await _fixture.GetAdminTokenAsync());
        (await client.PostAsJsonAsync($"{_fixture.BaseUrl}/admin/realms/{KeycloakFixture.TestRealmName}/identity-provider/instances", new
        {
            alias,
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
        })).EnsureSuccessStatusCode();
    }

    /// <summary>
    /// Follows Keycloak's redirects from <paramref name="url"/> and returns the first address of its identity provider
    /// broker, or of another host; what the last page said when neither came.
    /// </summary>
    private async Task<string> LeavesKeycloakForAsync(string url)
    {
        using var browser = Browser();
        var keycloak = new Uri(_fixture.BaseUrl).Authority;
        for (var hop = 0; hop < 6; hop++)
        {
            using var response = await browser.GetAsync(url);
            if (response.Headers.Location is null)
            {
                return $"(no redirect: HTTP {(int)response.StatusCode} at {new Uri(url).AbsolutePath})";
            }

            var next = new Uri(new Uri(url), response.Headers.Location);
            if (next.Authority != keycloak || next.AbsolutePath.Contains("/broker/", StringComparison.Ordinal))
            {
                return next.ToString();
            }

            url = next.ToString();
        }

        throw new InvalidOperationException("Too many redirects.");
    }

    /// <summary>GETs <paramref name="url"/>, following Keycloak's own redirects; the last status and page.</summary>
    private static async Task<(HttpStatusCode Status, string Page)> FollowAsync(HttpClient browser, string url)
    {
        for (var hop = 0; hop < 5; hop++)
        {
            using var response = await browser.GetAsync(url);
            if (response.StatusCode is HttpStatusCode.Found or HttpStatusCode.SeeOther or HttpStatusCode.Redirect)
            {
                url = new Uri(new Uri(url), response.Headers.Location!).ToString();
                continue;
            }

            return (response.StatusCode, await response.Content.ReadAsStringAsync());
        }

        throw new InvalidOperationException("Too many redirects.");
    }
}
