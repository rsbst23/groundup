using System.Security.Cryptography;
using FluentAssertions;
using GroundUp.Auth.Core;
using GroundUp.Auth.Core.Dtos;
using GroundUp.Auth.Core.Enums;
using GroundUp.Auth.Services.ClientKeys;
using GroundUp.Core.Abstractions;
using GroundUp.Services.Security;
using Microsoft.IdentityModel.Tokens;
using NSubstitute;

namespace GroundUp.Tests.Unit.Auth.ClientKeys;

/// <summary>
/// GU-143 design §4: the database provider keeps the private key encrypted under the master key, signs with it, and
/// fails clearly when the master key changed (G3).
/// </summary>
public sealed class DatabaseClientKeyProviderTests : IDisposable
{
    private static readonly byte[] Data = "header.payload"u8.ToArray();
    private readonly AesGcmSettingEncryptionProvider _encryption = Encryption(1);
    private readonly DatabaseClientKeyProvider _provider;

    public DatabaseClientKeyProviderTests()
    {
        _provider = new DatabaseClientKeyProvider(_encryption);
    }

    public void Dispose() => _provider.Dispose();

    [Theory]
    [InlineData(ClientKeyAlgorithms.ES256)]
    [InlineData(ClientKeyAlgorithms.PS256)]
    public async Task CreateAsync_ThenSignAsync_VerifiesWithThePublicJwk(string algorithm)
    {
        var key = await _provider.CreateAsync(algorithm);

        var signature = await _provider.SignAsync(key.ProviderReference, algorithm, Data);

        Verify(key.PublicJwk, Data, signature).Should().BeTrue();
        _provider.Name.Should().Be("database");
    }

    [Fact]
    public async Task CreateAsync_TheReferenceIsTheEncryptedPkcs8_NotTheKey()
    {
        var key = await _provider.CreateAsync(ClientKeyAlgorithms.ES256);

        // What is stored decrypts, under the master key, to the PKCS#8 of the key the JWK describes
        var pkcs8 = Convert.FromBase64String(_encryption.Decrypt(key.ProviderReference));
        using var loaded = ClientKeyMaterial.Load(pkcs8, ClientKeyAlgorithms.ES256);
        ClientKeyMaterial.PublicJwk(loaded, ClientKeyAlgorithms.ES256).Should().Be(key.PublicJwk);
        key.ProviderReference.Should().NotContain(Convert.ToBase64String(pkcs8)[..20]);
    }

    [Fact]
    public async Task ImportAsync_KeepsTheSuppliedKey()
    {
        using var supplied = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var expected = ClientKeyMaterial.PublicJwk(supplied, ClientKeyAlgorithms.ES256);

        var key = await _provider.ImportAsync(supplied.ExportPkcs8PrivateKey(), ClientKeyAlgorithms.ES256);

        key.PublicJwk.Should().Be(expected);
        Verify(key.PublicJwk, Data, await _provider.SignAsync(key.ProviderReference, ClientKeyAlgorithms.ES256, Data)).Should().BeTrue();
    }

    [Fact]
    public async Task SignAsync_UnderAnotherMasterKey_ThrowsCryptographicException()
    {
        var key = await _provider.CreateAsync(ClientKeyAlgorithms.ES256);
        using var otherDeployment = new DatabaseClientKeyProvider(Encryption(2));

        var act = () => otherDeployment.SignAsync(key.ProviderReference, ClientKeyAlgorithms.ES256, Data);

        await act.Should().ThrowAsync<CryptographicException>();
    }

    [Fact]
    public async Task EraseAsync_ThenSignAsync_StillSignsFromTheReference()
    {
        // Erasing only drops the copy in memory; the row's reference is cleared by the rotation
        var key = await _provider.CreateAsync(ClientKeyAlgorithms.ES256);
        await _provider.SignAsync(key.ProviderReference, ClientKeyAlgorithms.ES256, Data);

        await _provider.EraseAsync(key.ProviderReference, ClientKeyOrigin.Generated);

        Verify(key.PublicJwk, Data, await _provider.SignAsync(key.ProviderReference, ClientKeyAlgorithms.ES256, Data)).Should().BeTrue();
    }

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
}
