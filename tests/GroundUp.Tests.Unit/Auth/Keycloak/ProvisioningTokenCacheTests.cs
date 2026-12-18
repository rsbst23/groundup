using System.Net;
using System.Text;
using FluentAssertions;
using GroundUp.Auth.Keycloak;
using GroundUp.Auth.Services.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;

namespace GroundUp.Tests.Unit.Auth.Keycloak;

/// <summary>
/// GU-69: the provisioning client's tokens come from the master realm with its own credential, apart from the
/// shared realm's admin token; without a credential no call is made; <c>Invalidate</c> forces a new token.
/// </summary>
public sealed class ProvisioningTokenCacheTests
{
    private readonly RecordingHandler _handler = new();
    private readonly KeycloakOptions _options = new()
    {
        InternalBaseUrl = "http://keycloak:8080",
        SharedRealmName = "shared",
        AdminClientId = "shared-admin",
        AdminClientSecret = "shared-secret",
        ProvisioningClientId = "provisioning",
        ProvisioningClientSecret = "provisioning-secret"
    };

    [Fact]
    public async Task GetTokenAsync_UsesTheMasterRealmAndTheProvisioningCredential()
    {
        using var cache = CreateCache();

        var token = await cache.GetTokenAsync(CancellationToken.None);

        token.Should().Be("token-1");
        _handler.Requests.Should().ContainSingle();
        var (url, body) = _handler.Requests[0];
        url.Should().Be("http://keycloak:8080/realms/master/protocol/openid-connect/token");
        body.Should().Contain("client_id=provisioning").And.Contain("client_secret=provisioning-secret")
            .And.Contain("grant_type=client_credentials").And.NotContain("shared");
    }

    [Fact]
    public async Task GetTokenAsync_AdminCache_StillUsesTheSharedRealm()
    {
        var factory = Factory();
        using var admin = new AdminTokenCache(factory, Monitor(), NullLogger<AdminTokenCache>.Instance);

        await admin.GetTokenAsync(CancellationToken.None);

        _handler.Requests.Should().ContainSingle().Which.Url.Should().Be("http://keycloak:8080/realms/shared/protocol/openid-connect/token");
    }

    [Theory]
    [InlineData("", "provisioning-secret")]
    [InlineData("provisioning", "")]
    public async Task GetTokenAsync_NotConfigured_ReturnsNullWithoutACall(string clientId, string secret)
    {
        _options.ProvisioningClientId = clientId;
        _options.ProvisioningClientSecret = secret;
        using var cache = CreateCache();

        (await cache.GetTokenAsync(CancellationToken.None)).Should().BeNull();
        _handler.Requests.Should().BeEmpty();
    }

    [Fact]
    public async Task Invalidate_TheNextCallGetsANewToken()
    {
        using var cache = CreateCache();
        (await cache.GetTokenAsync(CancellationToken.None)).Should().Be("token-1");
        (await cache.GetTokenAsync(CancellationToken.None)).Should().Be("token-1", "cached");

        cache.Invalidate();

        (await cache.GetTokenAsync(CancellationToken.None)).Should().Be("token-2");
    }

    private ProvisioningTokenCache CreateCache()
        => new(Factory(), Monitor(), NullLogger<AdminTokenCache>.Instance);

    private IHttpClientFactory Factory()
    {
        var factory = Substitute.For<IHttpClientFactory>();
        factory.CreateClient("KeycloakAdmin").Returns(_ => new HttpClient(_handler, disposeHandler: false));
        return factory;
    }

    private IOptionsMonitor<KeycloakOptions> Monitor()
    {
        var monitor = Substitute.For<IOptionsMonitor<KeycloakOptions>>();
        monitor.CurrentValue.Returns(_options);
        monitor.OnChange(Arg.Any<Action<KeycloakOptions, string?>>()).Returns(Substitute.For<IDisposable>());
        return monitor;
    }

    private sealed class RecordingHandler : HttpMessageHandler
    {
        public List<(string Url, string Body)> Requests { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add((request.RequestUri!.ToString(), await request.Content!.ReadAsStringAsync(cancellationToken)));
            var json = $$"""{"access_token":"token-{{Requests.Count}}","expires_in":300}""";
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
        }
    }
}
