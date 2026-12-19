using System.Net;
using System.Text;
using FluentAssertions;
using GroundUp.Auth.Core;
using GroundUp.Auth.Core.Enums;
using GroundUp.Auth.Keycloak;
using GroundUp.Auth.Services.ClientKeys;
using GroundUp.Auth.Services.Configuration;
using GroundUp.Core.Results;
using Microsoft.Extensions.Options;
using NSubstitute;

namespace GroundUp.Tests.Unit.Auth.Keycloak;

/// <summary>
/// GU-143 design §5: every client call carries a signed assertion and no secret; the audience is the realm's issuer;
/// an <c>invalid_client</c> answer is retried once with a newly signed assertion and the key read again (G6); no
/// usable key means no call.
/// </summary>
public sealed class KeycloakClientAuthenticationTests
{
    private readonly ScriptedHandler _handler = new();
    private readonly IClientAssertionSigner _signer = Substitute.For<IClientAssertionSigner>();
    private int _signed;

    public KeycloakClientAuthenticationTests()
    {
        _signer.CreateAsync(Arg.Any<ClientKeyPurpose>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(_ => OperationResult<string>.Ok($"assertion-{++_signed}"));
    }

    [Fact]
    public async Task PostAsync_SendsTheAssertion_ForTheRealmsIssuer_AndNoSecret()
    {
        _handler.Respond(HttpStatusCode.OK, """{"access_token":"t"}""");

        var response = await Create().PostAsync("KeycloakIdp", "acme", KeycloakClientAuthentication.TokenEndpoint, "app",
            ClientKeyPurpose.KeycloakClients, new Dictionary<string, string> { ["grant_type"] = "authorization_code" }, CancellationToken.None);

        response.IsSuccess.Should().BeTrue();
        response.Body.Should().Contain("access_token");
        var (url, body) = _handler.Requests.Single();
        url.Should().Be("http://keycloak:8080/realms/acme/protocol/openid-connect/token");
        body.Should().Contain("grant_type=authorization_code").And.Contain("client_id=app")
            .And.Contain("client_assertion=assertion-1")
            .And.Contain("client_assertion_type=urn%3Aietf%3Aparams%3Aoauth%3Aclient-assertion-type%3Ajwt-bearer")
            .And.NotContain("client_secret");
        await _signer.Received(1).CreateAsync(ClientKeyPurpose.KeycloakClients, "app", "http://keycloak:8080/realms/acme", Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task PostAsync_InvalidClient_RetriesOnce_WithANewAssertion_AfterReadingTheKeyAgain()
    {
        _handler.Respond(HttpStatusCode.BadRequest, """{"error":"invalid_client","error_description":"Token reuse detected"}""");
        _handler.Respond(HttpStatusCode.OK, """{"access_token":"t"}""");

        var response = await Create().PostAsync("KeycloakAdmin", "shared", KeycloakClientAuthentication.TokenEndpoint, "admin",
            ClientKeyPurpose.KeycloakClients, new Dictionary<string, string> { ["grant_type"] = "client_credentials" }, CancellationToken.None);

        response.IsSuccess.Should().BeTrue();
        _handler.Requests.Should().HaveCount(2);
        _handler.Requests[0].Body.Should().Contain("client_assertion=assertion-1");
        _handler.Requests[1].Body.Should().Contain("client_assertion=assertion-2", "Keycloak refuses an assertion used twice");
        _signer.Received(1).Invalidate(ClientKeyPurpose.KeycloakClients);
    }

    [Fact]
    public async Task PostAsync_InvalidClientTwice_ReturnsTheSecondAnswer_WithoutLooping()
    {
        _handler.Respond(HttpStatusCode.Unauthorized, """{"error":"invalid_client"}""");
        _handler.Respond(HttpStatusCode.Unauthorized, """{"error":"invalid_client"}""");

        var response = await Create().PostAsync("KeycloakAdmin", "shared", KeycloakClientAuthentication.TokenEndpoint, "admin",
            ClientKeyPurpose.KeycloakClients, new Dictionary<string, string>(), CancellationToken.None);

        response.Status.Should().Be(HttpStatusCode.Unauthorized);
        _handler.Requests.Should().HaveCount(2);
    }

    [Fact]
    public async Task PostAsync_AnotherError_IsNotRetried()
    {
        _handler.Respond(HttpStatusCode.BadRequest, """{"error":"invalid_grant"}""");

        var response = await Create().PostAsync("KeycloakIdp", "acme", KeycloakClientAuthentication.TokenEndpoint, "app",
            ClientKeyPurpose.KeycloakClients, new Dictionary<string, string>(), CancellationToken.None);

        response.Status.Should().Be(HttpStatusCode.BadRequest);
        _handler.Requests.Should().ContainSingle();
    }

    [Fact]
    public async Task PostAsync_NoUsableKey_MakesNoCall_AndSaysWhy()
    {
        _signer.CreateAsync(Arg.Any<ClientKeyPurpose>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(OperationResult<string>.Fail("no key", 503, AuthErrorCodes.ClientKeyUnavailable));

        var response = await Create().PostAsync("KeycloakIdp", "acme", KeycloakClientAuthentication.TokenEndpoint, "app",
            ClientKeyPurpose.KeycloakClients, new Dictionary<string, string>(), CancellationToken.None);

        response.Failure!.ErrorCode.Should().Be(AuthErrorCodes.ClientKeyUnavailable);
        response.Status.Should().BeNull();
        _handler.Requests.Should().BeEmpty();
    }

    [Theory]
    [InlineData(HttpStatusCode.BadRequest, """{"error":"invalid_client"}""", true)]
    [InlineData(HttpStatusCode.Unauthorized, """{"error":"invalid_client","error_description":"x"}""", true)]
    [InlineData(HttpStatusCode.Unauthorized, """{"error":"invalid_request","error_description":"Authentication failed."}""", true)]
    [InlineData(HttpStatusCode.Unauthorized, "", true)]
    [InlineData(HttpStatusCode.BadRequest, """{"error":"invalid_grant"}""", false)]
    [InlineData(HttpStatusCode.Forbidden, """{"error":"invalid_client"}""", false)]
    [InlineData(HttpStatusCode.BadRequest, "not json", false)]
    [InlineData(HttpStatusCode.BadRequest, "", false)]
    [InlineData(HttpStatusCode.BadRequest, "[]", false)]
    public void IsInvalidClient_Any401_Or400WithInvalidClient(HttpStatusCode status, string body, bool expected)
        => KeycloakClientAuthentication.IsInvalidClient(status, body).Should().Be(expected);

    private KeycloakClientAuthentication Create()
    {
        var factory = Substitute.For<IHttpClientFactory>();
        factory.CreateClient(Arg.Any<string>()).Returns(_ => new HttpClient(_handler, disposeHandler: false));
        var options = Substitute.For<IOptionsMonitor<KeycloakOptions>>();
        options.CurrentValue.Returns(new KeycloakOptions { InternalBaseUrl = "http://keycloak:8080/" });
        return TestClientAuthentication.Create(factory, options, _signer);
    }

    private sealed class ScriptedHandler : HttpMessageHandler
    {
        private readonly Queue<(HttpStatusCode Status, string Body)> _answers = new();

        public List<(string Url, string Body)> Requests { get; } = [];

        public void Respond(HttpStatusCode status, string body) => _answers.Enqueue((status, body));

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add((request.RequestUri!.ToString(), await request.Content!.ReadAsStringAsync(cancellationToken)));
            var (status, body) = _answers.Dequeue();
            return new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        }
    }
}
