using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using FluentAssertions;
using GroundUp.Auth.Core;
using GroundUp.Auth.Core.Abstractions;
using GroundUp.Auth.Core.Dtos;
using GroundUp.Auth.Core.Enums;
using GroundUp.Auth.Data.Abstractions;
using GroundUp.Auth.Services.ClientKeys;
using GroundUp.Auth.Services.Configuration;
using GroundUp.Core.Abstractions;
using GroundUp.Services.Security;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using NSubstitute;

namespace GroundUp.Tests.Unit.Auth.ClientKeys;

/// <summary>
/// GU-143 design §5: the assertion's header and claims, its signature with the Active key (ES256 and PS256), a new
/// <c>jti</c> on every call (G6), <c>iat</c> 5 seconds back (G7), the reload interval of the key cache, and
/// <c>CLIENT_KEY_UNAVAILABLE</c> with no key, an unknown provider or a key that cannot be decrypted (G3).
/// </summary>
public sealed class ClientAssertionSignerTests : IDisposable
{
    private const string ClientId = "project-tracker-app";
    private const string Audience = "http://localhost:8080/realms/project-tracker";

    private readonly IClientKeyRepository _repository = Substitute.For<IClientKeyRepository>();
    private readonly TestClock _clock = new(new DateTimeOffset(2026, 12, 18, 12, 0, 0, TimeSpan.Zero));
    private readonly DatabaseClientKeyProvider _provider = new(Encryption(1));
    private readonly ServiceProvider _services;
    private readonly ActiveClientKeyCache _cache;
    private readonly ClientAssertionSigner _signer;

    public ClientAssertionSignerTests()
    {
        _services = new ServiceCollection().AddScoped(_ => _repository).BuildServiceProvider();
        var options = Substitute.For<IOptionsMonitor<AuthOptions>>();
        options.CurrentValue.Returns(new AuthOptions());
        _cache = new ActiveClientKeyCache(_services.GetRequiredService<IServiceScopeFactory>(), options, _clock);
        _signer = new ClientAssertionSigner(_cache, [_provider], _clock, NullLogger<ClientAssertionSigner>.Instance);
    }

    public void Dispose()
    {
        _provider.Dispose();
        _services.Dispose();
    }

    [Theory]
    [InlineData(ClientKeyAlgorithms.ES256)]
    [InlineData(ClientKeyAlgorithms.PS256)]
    public async Task CreateAsync_IsAJws_SignedWithTheActiveKey(string algorithm)
    {
        var (key, jwk) = await ActiveKeyAsync(algorithm);

        var result = await _signer.CreateAsync(ClientKeyPurpose.KeycloakClients, ClientId, Audience);

        result.Success.Should().BeTrue(result.Message);
        var parts = result.Data!.Split('.');
        parts.Should().HaveCount(3);
        var header = Json(parts[0]);
        header.GetProperty("alg").GetString().Should().Be(algorithm);
        header.GetProperty("kid").GetString().Should().Be(key.Kid);
        header.GetProperty("typ").GetString().Should().Be("JWT");
        Verify(jwk, Encoding.ASCII.GetBytes($"{parts[0]}.{parts[1]}"), Base64UrlEncoder.DecodeBytes(parts[2])).Should().BeTrue();
    }

    [Fact]
    public async Task CreateAsync_Claims_NameTheClient_TheRealm_AndLast60Seconds_From5SecondsBack()
    {
        await ActiveKeyAsync(ClientKeyAlgorithms.ES256);

        var result = await _signer.CreateAsync(ClientKeyPurpose.KeycloakClients, ClientId, Audience);

        var claims = Json(result.Data!.Split('.')[1]);
        claims.GetProperty("iss").GetString().Should().Be(ClientId);
        claims.GetProperty("sub").GetString().Should().Be(ClientId);
        claims.GetProperty("aud").GetString().Should().Be(Audience);
        var iat = claims.GetProperty("iat").GetInt64();
        iat.Should().Be(_clock.GetUtcNow().AddSeconds(-5).ToUnixTimeSeconds());
        claims.GetProperty("exp").GetInt64().Should().Be(iat + 60);
        claims.EnumerateObject().Select(p => p.Name).Should().BeEquivalentTo(["iss", "sub", "aud", "jti", "iat", "exp"]);
    }

    [Fact]
    public async Task CreateAsync_EveryCall_HasANewJti()
    {
        await ActiveKeyAsync(ClientKeyAlgorithms.ES256);

        var jtis = new List<string>();
        for (var i = 0; i < 20; i++)
        {
            var result = await _signer.CreateAsync(ClientKeyPurpose.KeycloakClients, ClientId, Audience);
            jtis.Add(Json(result.Data!.Split('.')[1]).GetProperty("jti").GetString()!);
        }

        jtis.Should().OnlyHaveUniqueItems("the identity provider refuses an assertion used twice");
    }

    [Fact]
    public async Task CreateAsync_NoActiveKey_503ClientKeyUnavailable()
    {
        var result = await _signer.CreateAsync(ClientKeyPurpose.KeycloakClients, ClientId, Audience);

        result.StatusCode.Should().Be(503);
        result.ErrorCode.Should().Be(AuthErrorCodes.ClientKeyUnavailable);
        result.Message.Should().NotContain("database").And.NotContain("PRIVATE");
    }

    [Fact]
    public async Task CreateAsync_UsesThePurposesOwnKey()
    {
        await ActiveKeyAsync(ClientKeyAlgorithms.ES256);

        var result = await _signer.CreateAsync(ClientKeyPurpose.Provisioning, "project-tracker-provisioning", Audience);

        result.ErrorCode.Should().Be(AuthErrorCodes.ClientKeyUnavailable, "the provisioning client has its own key (D10)");
    }

    [Fact]
    public async Task CreateAsync_ProviderNotRegistered_503()
    {
        var (key, _) = await ActiveKeyAsync(ClientKeyAlgorithms.ES256);
        _repository.GetActiveAsync(ClientKeyPurpose.KeycloakClients, Arg.Any<CancellationToken>()).Returns(key with { Provider = "aws-kms" });
        _cache.Invalidate(ClientKeyPurpose.KeycloakClients);

        var result = await _signer.CreateAsync(ClientKeyPurpose.KeycloakClients, ClientId, Audience);

        result.ErrorCode.Should().Be(AuthErrorCodes.ClientKeyUnavailable);
    }

    [Fact]
    public async Task CreateAsync_KeyEncryptedUnderAnotherMasterKey_503_AndTriesTheDatabaseAgainNextTime()
    {
        using var otherDeployment = new DatabaseClientKeyProvider(Encryption(2));
        var created = await otherDeployment.CreateAsync(ClientKeyAlgorithms.ES256);
        _repository.GetActiveAsync(ClientKeyPurpose.KeycloakClients, Arg.Any<CancellationToken>()).Returns(Stored(created, ClientKeyAlgorithms.ES256));

        var result = await _signer.CreateAsync(ClientKeyPurpose.KeycloakClients, ClientId, Audience);
        await _signer.CreateAsync(ClientKeyPurpose.KeycloakClients, ClientId, Audience);

        result.StatusCode.Should().Be(503);
        result.ErrorCode.Should().Be(AuthErrorCodes.ClientKeyUnavailable);
        await _repository.Received(2).GetActiveAsync(ClientKeyPurpose.KeycloakClients, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task TheKeyCache_ReadsTheDatabaseOncePerReloadInterval_AndAgainAfterInvalidate()
    {
        await ActiveKeyAsync(ClientKeyAlgorithms.ES256);

        await _signer.CreateAsync(ClientKeyPurpose.KeycloakClients, ClientId, Audience);
        _clock.Advance(TimeSpan.FromSeconds(59));
        await _signer.CreateAsync(ClientKeyPurpose.KeycloakClients, ClientId, Audience);
        await _repository.Received(1).GetActiveAsync(ClientKeyPurpose.KeycloakClients, Arg.Any<CancellationToken>());

        _clock.Advance(TimeSpan.FromSeconds(2));
        await _signer.CreateAsync(ClientKeyPurpose.KeycloakClients, ClientId, Audience);
        await _repository.Received(2).GetActiveAsync(ClientKeyPurpose.KeycloakClients, Arg.Any<CancellationToken>());

        _signer.Invalidate(ClientKeyPurpose.KeycloakClients);
        await _signer.CreateAsync(ClientKeyPurpose.KeycloakClients, ClientId, Audience);
        await _repository.Received(3).GetActiveAsync(ClientKeyPurpose.KeycloakClients, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task TheKeyCache_SeesARotationAfterTheReloadInterval()
    {
        var (first, _) = await ActiveKeyAsync(ClientKeyAlgorithms.ES256);
        await _signer.CreateAsync(ClientKeyPurpose.KeycloakClients, ClientId, Audience);
        var (second, _) = await ActiveKeyAsync(ClientKeyAlgorithms.PS256);

        var stillOld = await _signer.CreateAsync(ClientKeyPurpose.KeycloakClients, ClientId, Audience);
        _clock.Advance(TimeSpan.FromSeconds(61));
        var rotated = await _signer.CreateAsync(ClientKeyPurpose.KeycloakClients, ClientId, Audience);

        Json(stillOld.Data!.Split('.')[0]).GetProperty("kid").GetString().Should().Be(first.Kid);
        Json(rotated.Data!.Split('.')[0]).GetProperty("kid").GetString().Should().Be(second.Kid);
        Json(rotated.Data.Split('.')[0]).GetProperty("alg").GetString().Should().Be(ClientKeyAlgorithms.PS256);
    }

    private async Task<(StoredClientKeyDto Key, JsonWebKeyDto Jwk)> ActiveKeyAsync(string algorithm)
    {
        var created = await _provider.CreateAsync(algorithm);
        var key = Stored(created, algorithm);
        _repository.GetActiveAsync(ClientKeyPurpose.KeycloakClients, Arg.Any<CancellationToken>()).Returns(key);
        return (key, created.PublicJwk);
    }

    private static StoredClientKeyDto Stored(ProviderKey created, string algorithm) => new()
    {
        Id = Guid.NewGuid(),
        Kid = ClientKeyMaterial.NewKid(),
        Purpose = ClientKeyPurpose.KeycloakClients,
        Provider = "database",
        ProviderReference = created.ProviderReference,
        Algorithm = algorithm,
        PublicJwk = JsonSerializer.Serialize(created.PublicJwk),
        Thumbprint = ClientKeyMaterial.Thumbprint(created.PublicJwk),
        Status = ClientKeyStatus.Active
    };

    private static JsonElement Json(string base64Url) => JsonDocument.Parse(Base64UrlEncoder.DecodeBytes(base64Url)).RootElement;

    private static AesGcmSettingEncryptionProvider Encryption(byte seed)
    {
        var masterKey = Substitute.For<IMasterKeyProvider>();
        masterKey.GetKey().Returns(Enumerable.Range(0, 32).Select(i => (byte)(i + seed)).ToArray());
        return new AesGcmSettingEncryptionProvider(masterKey);
    }

    private static bool Verify(JsonWebKeyDto jwk, byte[] data, byte[] signature)
    {
        if (jwk.Kty == "EC")
        {
            using var ec = ECDsa.Create(new ECParameters
            {
                Curve = ECCurve.NamedCurves.nistP256,
                Q = new ECPoint { X = Base64UrlEncoder.DecodeBytes(jwk.X), Y = Base64UrlEncoder.DecodeBytes(jwk.Y) }
            });
            return ec.VerifyData(data, signature, HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
        }

        using var rsa = RSA.Create(new RSAParameters { Modulus = Base64UrlEncoder.DecodeBytes(jwk.N), Exponent = Base64UrlEncoder.DecodeBytes(jwk.E) });
        return rsa.VerifyData(data, signature, HashAlgorithmName.SHA256, RSASignaturePadding.Pss);
    }

    private sealed class TestClock(DateTimeOffset now) : TimeProvider
    {
        private DateTimeOffset _now = now;

        public override DateTimeOffset GetUtcNow() => _now;

        public void Advance(TimeSpan by) => _now += by;
    }
}
