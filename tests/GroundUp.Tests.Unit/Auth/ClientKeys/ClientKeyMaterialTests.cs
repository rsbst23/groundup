using System.Security.Cryptography;
using FluentAssertions;
using GroundUp.Auth.Core;
using GroundUp.Auth.Core.Dtos;
using GroundUp.Auth.Services.ClientKeys;
using Microsoft.IdentityModel.Tokens;

namespace GroundUp.Tests.Unit.Auth.ClientKeys;

/// <summary>
/// GU-143 design §4 and G9: generating ES256 and PS256 keys, their public JWK and RFC 7638 thumbprint, signatures in
/// JWS form, and the checks on a PEM a System Admin imports.
/// </summary>
public sealed class ClientKeyMaterialTests
{
    private static readonly byte[] Data = "header.payload"u8.ToArray();

    [Fact]
    public void Generate_ES256_IsAP256Key_WithAnEcJwk()
    {
        using var key = ClientKeyMaterial.Generate(ClientKeyAlgorithms.ES256);

        var jwk = ClientKeyMaterial.PublicJwk(key, ClientKeyAlgorithms.ES256);

        key.Should().BeAssignableTo<ECDsa>();
        jwk.Kty.Should().Be("EC");
        jwk.Crv.Should().Be("P-256");
        jwk.Alg.Should().Be("ES256");
        jwk.Use.Should().Be("sig");
        Base64UrlEncoder.DecodeBytes(jwk.X).Should().HaveCount(32);
        Base64UrlEncoder.DecodeBytes(jwk.Y).Should().HaveCount(32);
        jwk.N.Should().BeNull();
        jwk.Kid.Should().BeNull("the caller gives the key its id");
    }

    [Fact]
    public void Generate_PS256_IsA3072BitRsaKey_WithAnRsaJwk()
    {
        using var key = ClientKeyMaterial.Generate(ClientKeyAlgorithms.PS256);

        var jwk = ClientKeyMaterial.PublicJwk(key, ClientKeyAlgorithms.PS256);

        key.KeySize.Should().Be(3072);
        jwk.Kty.Should().Be("RSA");
        jwk.Alg.Should().Be("PS256");
        Base64UrlEncoder.DecodeBytes(jwk.N).Should().HaveCount(384);
        jwk.E.Should().Be("AQAB");
        jwk.X.Should().BeNull();
    }

    [Fact]
    public void Generate_UnsupportedAlgorithm_Throws()
    {
        var act = () => ClientKeyMaterial.Generate("RS256");

        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Sign_ES256_Is64Bytes_AndVerifiesWithThePublicJwk()
    {
        using var key = ClientKeyMaterial.Generate(ClientKeyAlgorithms.ES256);
        var jwk = ClientKeyMaterial.PublicJwk(key, ClientKeyAlgorithms.ES256);

        var signature = ClientKeyMaterial.Sign(key, ClientKeyAlgorithms.ES256, Data);

        signature.Should().HaveCount(64, "JWS uses r‖s, not DER");
        using var verifier = ECDsa.Create(new ECParameters
        {
            Curve = ECCurve.NamedCurves.nistP256,
            Q = new ECPoint { X = Base64UrlEncoder.DecodeBytes(jwk.X), Y = Base64UrlEncoder.DecodeBytes(jwk.Y) }
        });
        verifier.VerifyData(Data, signature, HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation)
            .Should().BeTrue();
    }

    [Fact]
    public void Sign_PS256_VerifiesWithThePublicJwk_AsRsaPss()
    {
        using var key = ClientKeyMaterial.Generate(ClientKeyAlgorithms.PS256);
        var jwk = ClientKeyMaterial.PublicJwk(key, ClientKeyAlgorithms.PS256);

        var signature = ClientKeyMaterial.Sign(key, ClientKeyAlgorithms.PS256, Data);

        using var verifier = RSA.Create(new RSAParameters
        {
            Modulus = Base64UrlEncoder.DecodeBytes(jwk.N),
            Exponent = Base64UrlEncoder.DecodeBytes(jwk.E)
        });
        verifier.VerifyData(Data, signature, HashAlgorithmName.SHA256, RSASignaturePadding.Pss).Should().BeTrue();
        verifier.VerifyData(Data, signature, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1).Should().BeFalse("PS256 is PSS, not PKCS#1 v1.5");
    }

    [Fact]
    public void Sign_KeyOfTheOtherAlgorithm_Throws()
    {
        using var key = ClientKeyMaterial.Generate(ClientKeyAlgorithms.ES256);

        var act = () => ClientKeyMaterial.Sign(key, ClientKeyAlgorithms.PS256, Data);

        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Thumbprint_IsRfc7638s_ExampleValue()
    {
        // RFC 7638 §3.1
        var jwk = new JsonWebKeyDto("RSA", Kid: "2011-04-29", Alg: "RS256",
            N: "0vx7agoebGcQSuuPiLJXZptN9nndrQmbXEps2aiAFbWhM78LhWx4cbbfAAtVT86zwu1RK7aPFFxuhDR1L6tSoc_BJECPebWKRXjBZCiFV4n3oknjhMstn64tZ_2W-5JsGY4Hc5n9yBXArwl93lqt7_RN5w6Cf0h4QyQ5v-65YGjQR0_FDW2QvzqY368QQMicAtaSqzs8KJZgnYb9c7d0zgdAZHzu6qMQvRL5hajrn1n91CbOpbISD08qNLyrdkt-bFTWhAI4vMQFh6WeZu0fM4lFd2NcRwr3XPksINHaQ-G_xBniIqbw0Ls1jF44-csFCur-kEgU8awapJzKnqDKgw",
            E: "AQAB");

        ClientKeyMaterial.Thumbprint(jwk).Should().Be("NzbLsXh8uDCcd-6MNwXF4W_7noWXFZAfHkxZsRGC9Xs");
    }

    [Fact]
    public void Thumbprint_IgnoresKidAndAlg_AndDiffersBetweenKeys()
    {
        using var one = ClientKeyMaterial.Generate(ClientKeyAlgorithms.ES256);
        using var two = ClientKeyMaterial.Generate(ClientKeyAlgorithms.ES256);
        var jwk = ClientKeyMaterial.PublicJwk(one, ClientKeyAlgorithms.ES256);

        ClientKeyMaterial.Thumbprint(jwk with { Kid = "a" }).Should().Be(ClientKeyMaterial.Thumbprint(jwk with { Kid = "b" }));
        ClientKeyMaterial.Thumbprint(jwk)
            .Should().NotBe(ClientKeyMaterial.Thumbprint(ClientKeyMaterial.PublicJwk(two, ClientKeyAlgorithms.ES256)));
    }

    [Fact]
    public void NewKid_Is128RandomBits_Base64Url()
    {
        var kids = Enumerable.Range(0, 100).Select(_ => ClientKeyMaterial.NewKid()).ToList();

        kids.Should().OnlyHaveUniqueItems();
        kids.Should().AllSatisfy(kid =>
        {
            kid.Should().HaveLength(22);
            kid.Should().MatchRegex("^[A-Za-z0-9_-]+$");
        });
    }

    [Fact]
    public void ParsePem_P256Pkcs8_IsES256_AndLoadsBack()
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var expected = ClientKeyMaterial.PublicJwk(key, ClientKeyAlgorithms.ES256);

        var result = ClientKeyMaterial.ParsePem(key.ExportPkcs8PrivateKeyPem());

        result.Success.Should().BeTrue(result.Message);
        result.Data!.Algorithm.Should().Be(ClientKeyAlgorithms.ES256);
        using var loaded = ClientKeyMaterial.Load(result.Data.Pkcs8, ClientKeyAlgorithms.ES256);
        ClientKeyMaterial.PublicJwk(loaded, ClientKeyAlgorithms.ES256).Should().Be(expected);
    }

    [Theory]
    [InlineData(3072)]
    [InlineData(4096)]
    public void ParsePem_RsaOfAtLeast3072Bits_IsPS256(int bits)
    {
        using var key = RSA.Create(bits);

        var result = ClientKeyMaterial.ParsePem(key.ExportPkcs8PrivateKeyPem());

        result.Success.Should().BeTrue(result.Message);
        result.Data!.Algorithm.Should().Be(ClientKeyAlgorithms.PS256);
    }

    [Fact]
    public void ParsePem_AcceptsSurroundingWhitespace()
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);

        ClientKeyMaterial.ParsePem("\n  " + key.ExportPkcs8PrivateKeyPem() + "\n\n").Success.Should().BeTrue();
    }

    public static TheoryData<string, string, string> RefusedPems()
    {
        using var p256 = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        using var p384 = ECDsa.Create(ECCurve.NamedCurves.nistP384);
        using var rsa2048 = RSA.Create(2048);
        using var rsa3072 = RSA.Create(3072);
        var encrypted = p256.ExportEncryptedPkcs8PrivateKeyPem(
            "password", new PbeParameters(PbeEncryptionAlgorithm.Aes256Cbc, HashAlgorithmName.SHA256, 100_000));
        return new TheoryData<string, string, string>
        {
            { "empty", "", "Paste a private key" },
            { "not PEM", "just some text", "not a PEM block" },
            { "too long", new string('A', ClientKeyMaterial.MaxPemLength + 1), "longer than" },
            { "encrypted PKCS#8", encrypted, "encrypted with a password" },
            { "SEC1", p256.ExportECPrivateKeyPem(), "older EC PRIVATE KEY format" },
            { "PKCS#1", rsa3072.ExportRSAPrivateKeyPem(), "older RSA PRIVATE KEY format" },
            { "public key", p256.ExportSubjectPublicKeyInfoPem(), "PUBLIC KEY, not a private key" },
            { "P-384", p384.ExportPkcs8PrivateKeyPem(), "not on P-256" },
            { "RSA 2048", rsa2048.ExportPkcs8PrivateKeyPem(), "2048 bits" },
            { "damaged", "-----BEGIN PRIVATE KEY-----\nAAAA\n-----END PRIVATE KEY-----", "neither P-256" }
        };
    }

    [Theory]
    [MemberData(nameof(RefusedPems))]
    public void ParsePem_Refused_400ClientKeyInvalid_SayingWhy(string because, string pem, string reason)
    {
        var result = ClientKeyMaterial.ParsePem(pem);

        result.Success.Should().BeFalse(because);
        result.StatusCode.Should().Be(400);
        result.ErrorCode.Should().Be(AuthErrorCodes.ClientKeyInvalid);
        result.Message.Should().Contain(reason);
    }

    [Fact]
    public void ParsePem_OlderFormats_SayHowToConvert()
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);

        ClientKeyMaterial.ParsePem(key.ExportECPrivateKeyPem()).Message.Should().Contain("openssl pkey");
    }
}
