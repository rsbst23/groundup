using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using GroundUp.Auth.Core;
using GroundUp.Auth.Core.Dtos;
using GroundUp.Auth.Core.Enums;
using GroundUp.Auth.Services.ClientKeys;
using GroundUp.Core.Results;
using Microsoft.IdentityModel.Tokens;

namespace GroundUp.Tests.Integration.Auth.Keycloak;

/// <summary>
/// The Keycloak container's test key (GU-143): one ES256 key in memory that every GroundUp client in the container
/// accepts, signing assertions as <see cref="ClientAssertionSigner"/> does (a new <c>jti</c>, 60 seconds, <c>iat</c> 5
/// seconds back). Counts the assertions it signed, so tests can see a retry.
/// </summary>
public sealed class FixtureClientKeySigner : IClientAssertionSigner, IDisposable
{
    private readonly ECDsa _key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
    private int _signed;

    /// <summary>
    /// Initializes a new instance of <see cref="FixtureClientKeySigner"/>.
    /// </summary>
    public FixtureClientKeySigner()
    {
        Jwk = ClientKeyMaterial.PublicJwk(_key, ClientKeyAlgorithms.ES256) with { Kid = "fixture-key" };
    }

    /// <summary>The public key the container's clients carry.</summary>
    public JsonWebKeyDto Jwk { get; }

    /// <summary>How many assertions were signed.</summary>
    public int Signed => _signed;

    /// <inheritdoc />
    public Task<OperationResult<string>> CreateAsync(ClientKeyPurpose purpose, string clientId, string audience, CancellationToken cancellationToken = default)
    {
        Interlocked.Increment(ref _signed);
        var issuedAt = DateTimeOffset.UtcNow.AddSeconds(-5);
        var header = Base64UrlEncoder.Encode(JsonSerializer.SerializeToUtf8Bytes(new { alg = ClientKeyAlgorithms.ES256, kid = Jwk.Kid, typ = "JWT" }));
        var claims = Base64UrlEncoder.Encode(JsonSerializer.SerializeToUtf8Bytes(new
        {
            iss = clientId,
            sub = clientId,
            aud = audience,
            jti = ClientKeyMaterial.NewKid(),
            iat = issuedAt.ToUnixTimeSeconds(),
            exp = issuedAt.AddSeconds(60).ToUnixTimeSeconds()
        }));
        var signature = ClientKeyMaterial.Sign(_key, ClientKeyAlgorithms.ES256, Encoding.ASCII.GetBytes($"{header}.{claims}"));
        return Task.FromResult(OperationResult<string>.Ok($"{header}.{claims}.{Base64UrlEncoder.Encode(signature)}"));
    }

    /// <inheritdoc />
    public void Invalidate(ClientKeyPurpose purpose)
    {
    }

    /// <inheritdoc />
    public void Dispose() => _key.Dispose();
}
