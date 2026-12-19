using System.Net;
using System.Text;
using GroundUp.Auth.Core.Enums;
using GroundUp.Auth.Keycloak;
using GroundUp.Auth.Services.ClientKeys;
using GroundUp.Auth.Services.Configuration;
using GroundUp.Core.Results;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;

namespace GroundUp.Tests.Unit.Auth.Keycloak;

/// <summary>
/// A <see cref="KeycloakClientAuthentication"/> for unit tests (GU-143): a substitute signer that returns
/// <see cref="Assertion"/>, and a discovery document that names each realm's issuer
/// (<c>{base}/realms/{realm}</c>) without a network. Token requests go to the test's own HTTP client factory.
/// </summary>
internal static class TestClientAuthentication
{
    /// <summary>What the substitute signer returns.</summary>
    public const string Assertion = "header.claims.signature";

    /// <summary>A signer that signs every request with <see cref="Assertion"/>.</summary>
    public static IClientAssertionSigner Signer()
    {
        var signer = Substitute.For<IClientAssertionSigner>();
        signer.CreateAsync(Arg.Any<ClientKeyPurpose>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(OperationResult<string>.Ok(Assertion));
        return signer;
    }

    /// <summary>The client authentication over <paramref name="tokenRequests"/>, signing with <paramref name="signer"/> (or <see cref="Signer"/>).</summary>
    public static KeycloakClientAuthentication Create(
        IHttpClientFactory tokenRequests, IOptionsMonitor<KeycloakOptions> options, IClientAssertionSigner? signer = null)
    {
        var discovery = Substitute.For<IHttpClientFactory>();
        discovery.CreateClient(Arg.Any<string>()).Returns(_ => new HttpClient(new DiscoveryHandler()));
        var issuers = new KeycloakIssuerCache(discovery, options, NullLogger<KeycloakIssuerCache>.Instance);
        return new KeycloakClientAuthentication(tokenRequests, options, signer ?? Signer(), issuers, NullLogger<KeycloakClientAuthentication>.Instance);
    }

    /// <summary>Answers <c>/realms/{realm}/.well-known/openid-configuration</c> with that realm's issuer.</summary>
    private sealed class DiscoveryHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var uri = request.RequestUri!;
            var realmPath = uri.AbsolutePath[..uri.AbsolutePath.IndexOf("/.well-known", StringComparison.Ordinal)];
            var json = $$"""{"issuer":"{{uri.GetLeftPart(UriPartial.Authority)}}{{realmPath}}"}""";
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") });
        }
    }
}
