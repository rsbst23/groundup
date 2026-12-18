using System.Security.Cryptography;
using System.Text;
using GroundUp.Auth.Core;
using GroundUp.Auth.Core.Dtos;
using GroundUp.Core.Results;
using Microsoft.IdentityModel.Tokens;

namespace GroundUp.Auth.Services.ClientKeys;

/// <summary>
/// The cryptography of the API's client keys (GU-143), independent of where a key is kept: generating ES256 and
/// PS256 keys, reading a PEM a System Admin supplies, the public JWK and its RFC 7638 thumbprint, and signing in JWS
/// form. Uses .NET's <see cref="ECDsa"/> and <see cref="RSA"/>, which call the operating system's library (FIPS
/// validated when the host runs in FIPS mode, GU-144).
/// </summary>
internal static class ClientKeyMaterial
{
    /// <summary>The RSA size of a generated PS256 key, and the smallest accepted on import.</summary>
    public const int RsaKeySizeBits = 3072;

    /// <summary>The largest PEM accepted on import, in characters (G9).</summary>
    public const int MaxPemLength = 16 * 1024;

    private const string ConvertHint = "Convert it with: openssl pkey -in key.pem -out key-pkcs8.pem";

    /// <summary>A private key read from a PEM: PKCS#8 DER and the algorithm it is for.</summary>
    public sealed record ParsedPrivateKey(byte[] Pkcs8, string Algorithm);

    /// <summary>A new random key id (128 bits, base64url): not derived from the key.</summary>
    public static string NewKid() => Base64UrlEncoder.Encode(RandomNumberGenerator.GetBytes(16));

    /// <summary>Creates a key for <paramref name="algorithm"/>; the caller owns (and should dispose) it.</summary>
    public static AsymmetricAlgorithm Generate(string algorithm) => algorithm switch
    {
        ClientKeyAlgorithms.ES256 => ECDsa.Create(ECCurve.NamedCurves.nistP256),
        ClientKeyAlgorithms.PS256 => RSA.Create(RsaKeySizeBits),
        _ => throw new ArgumentException($"Unsupported client key algorithm '{algorithm}'.", nameof(algorithm))
    };

    /// <summary>Loads a PKCS#8 private key for <paramref name="algorithm"/>; the caller owns (and should dispose) it.</summary>
    public static AsymmetricAlgorithm Load(ReadOnlySpan<byte> pkcs8, string algorithm)
    {
        AsymmetricAlgorithm key = algorithm switch
        {
            ClientKeyAlgorithms.ES256 => ECDsa.Create(),
            ClientKeyAlgorithms.PS256 => RSA.Create(),
            _ => throw new ArgumentException($"Unsupported client key algorithm '{algorithm}'.", nameof(algorithm))
        };
        try
        {
            key.ImportPkcs8PrivateKey(pkcs8, out _);
            if (key is ECDsa ec && !IsP256(ec))
            {
                throw new CryptographicException("The key is not on P-256.");
            }

            return key;
        }
        catch
        {
            key.Dispose();
            throw;
        }
    }

    /// <summary>The key's private half as PKCS#8 DER. Clear the array when done with it.</summary>
    public static byte[] ExportPkcs8(AsymmetricAlgorithm key) => key.ExportPkcs8PrivateKey();

    /// <summary>The public JWK of <paramref name="key"/> for <paramref name="algorithm"/>, without a <c>kid</c>.</summary>
    public static JsonWebKeyDto PublicJwk(AsymmetricAlgorithm key, string algorithm) => key switch
    {
        ECDsa ec => EcJwk(ec.ExportParameters(includePrivateParameters: false), algorithm),
        RSA rsa => RsaJwk(rsa.ExportParameters(includePrivateParameters: false), algorithm),
        _ => throw new ArgumentException("Unsupported key type.", nameof(key))
    };

    /// <summary>
    /// The RFC 7638 thumbprint (SHA-256, base64url) of a public JWK: the required members in lexicographic order, no
    /// whitespace. Two JWKs of the same key have the same thumbprint whatever their <c>kid</c>.
    /// </summary>
    public static string Thumbprint(JsonWebKeyDto jwk)
    {
        var canonical = jwk.Kty switch
        {
            "EC" => $"{{\"crv\":\"{jwk.Crv}\",\"kty\":\"EC\",\"x\":\"{jwk.X}\",\"y\":\"{jwk.Y}\"}}",
            "RSA" => $"{{\"e\":\"{jwk.E}\",\"kty\":\"RSA\",\"n\":\"{jwk.N}\"}}",
            _ => throw new ArgumentException($"Unsupported key type '{jwk.Kty}'.", nameof(jwk))
        };
        return Base64UrlEncoder.Encode(SHA256.HashData(Encoding.UTF8.GetBytes(canonical)));
    }

    /// <summary>Signs <paramref name="data"/> in JWS form (ES256: IEEE P1363 <c>r‖s</c>; PS256: RSA-PSS, SHA-256).</summary>
    public static byte[] Sign(AsymmetricAlgorithm key, string algorithm, ReadOnlySpan<byte> data) => (algorithm, key) switch
    {
        (ClientKeyAlgorithms.ES256, ECDsa ec) => ec.SignData(data, HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation),
        (ClientKeyAlgorithms.PS256, RSA rsa) => rsa.SignData(data, HashAlgorithmName.SHA256, RSASignaturePadding.Pss),
        _ => throw new ArgumentException($"The key does not match algorithm '{algorithm}'.", nameof(algorithm))
    };

    /// <summary>
    /// Reads a private key a System Admin supplied (G9): PEM <c>PRIVATE KEY</c> (PKCS#8, unencrypted) only, P-256
    /// (ES256) or RSA of at least 3072 bits (PS256). Anything else is 400 <c>CLIENT_KEY_INVALID</c> saying why.
    /// </summary>
    public static OperationResult<ParsedPrivateKey> ParsePem(string? pem)
    {
        if (string.IsNullOrWhiteSpace(pem))
        {
            return Invalid("Paste a private key in PEM form (-----BEGIN PRIVATE KEY-----).");
        }

        if (pem.Length > MaxPemLength)
        {
            return Invalid($"The key is longer than {MaxPemLength} characters; a P-256 or RSA private key is much shorter.");
        }

        if (!PemEncoding.TryFind(pem, out var fields))
        {
            return Invalid("That is not a PEM block (-----BEGIN PRIVATE KEY-----).");
        }

        var label = pem[fields.Label];
        switch (label)
        {
            case "PRIVATE KEY":
                break;
            case "ENCRYPTED PRIVATE KEY":
                return Invalid($"The key is encrypted with a password; supply it unencrypted. {ConvertHint}");
            case "EC PRIVATE KEY":
            case "RSA PRIVATE KEY":
                return Invalid($"The key is in the older {label} format; supply it as PKCS#8 (PRIVATE KEY). {ConvertHint}");
            default:
                return Invalid($"That is a {label}, not a private key.");
        }

        byte[] der;
        try
        {
            der = Convert.FromBase64String(pem[fields.Base64Data]);
        }
        catch (FormatException)
        {
            return Invalid("The PEM block is damaged (its base64 does not decode).");
        }

        var result = Classify(der);
        if (!result.Success)
        {
            // The caller only gets the bytes of an accepted key, and clears them
            CryptographicOperations.ZeroMemory(der);
        }

        return result;
    }

    private static OperationResult<ParsedPrivateKey> Classify(byte[] der)
    {
        using (var ec = ECDsa.Create())
        {
            try
            {
                ec.ImportPkcs8PrivateKey(der, out _);
                return IsP256(ec)
                    ? OperationResult<ParsedPrivateKey>.Ok(new ParsedPrivateKey(der, ClientKeyAlgorithms.ES256))
                    : Invalid("The EC key is not on P-256; only P-256 (ES256) is accepted.");
            }
            catch (CryptographicException)
            {
                // Not an EC key: try RSA
            }
        }

        using (var rsa = RSA.Create())
        {
            try
            {
                rsa.ImportPkcs8PrivateKey(der, out _);
                return rsa.KeySize >= RsaKeySizeBits
                    ? OperationResult<ParsedPrivateKey>.Ok(new ParsedPrivateKey(der, ClientKeyAlgorithms.PS256))
                    : Invalid($"The RSA key has {rsa.KeySize} bits; at least {RsaKeySizeBits} are required.");
            }
            catch (CryptographicException)
            {
                // Neither
            }
        }

        return Invalid("The key is neither P-256 (ES256) nor RSA (PS256).");
    }

    private static bool IsP256(ECDsa ec)
    {
        var curve = ec.ExportParameters(includePrivateParameters: false).Curve;
        var p256 = ECCurve.NamedCurves.nistP256.Oid;
        return curve.IsNamed
            && (curve.Oid.Value is { } value ? value == p256.Value : curve.Oid.FriendlyName == p256.FriendlyName);
    }

    private static JsonWebKeyDto EcJwk(ECParameters parameters, string algorithm) => new(
        Kty: "EC", Kid: null, Alg: algorithm, Crv: "P-256",
        X: Base64UrlEncoder.Encode(parameters.Q.X!), Y: Base64UrlEncoder.Encode(parameters.Q.Y!));

    private static JsonWebKeyDto RsaJwk(RSAParameters parameters, string algorithm) => new(
        Kty: "RSA", Kid: null, Alg: algorithm,
        N: Base64UrlEncoder.Encode(parameters.Modulus!), E: Base64UrlEncoder.Encode(parameters.Exponent!));

    private static OperationResult<ParsedPrivateKey> Invalid(string message)
        => OperationResult<ParsedPrivateKey>.Fail(message, 400, AuthErrorCodes.ClientKeyInvalid);
}
