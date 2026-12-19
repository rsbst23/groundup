using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using GroundUp.Auth.Keycloak;
using GroundUp.Auth.Services.ClientKeys;
using Microsoft.IdentityModel.Tokens;

namespace GroundUp.Tests.Integration.Auth.Keycloak;

/// <summary>
/// Client assertions built by hand (GU-143), for tests that must send exactly one: a good one, or one Keycloak must
/// refuse (no signature, an HMAC, a key it does not carry). Calls go straight to the token endpoint, without the
/// API's retry on <c>invalid_client</c>, so a refusal is seen as Keycloak gave it.
/// </summary>
internal static class ClientAssertions
{
    /// <summary>The form value of <c>client_assertion_type</c> for <c>private_key_jwt</c>.</summary>
    public const string AssertionType = "urn:ietf:params:oauth:client-assertion-type:jwt-bearer";

    /// <summary>An assertion signed with <paramref name="key"/>, as <see cref="ClientAssertionSigner"/> builds it.</summary>
    public static string Signed(AsymmetricAlgorithm key, string algorithm, string kid, string clientId, string audience)
        => Build(new { alg = algorithm, kid, typ = "JWT" }, clientId, audience, input => ClientKeyMaterial.Sign(key, algorithm, input));

    /// <summary>An assertion whose signing is done by <paramref name="sign"/> (a key provider, for a key no longer in use).</summary>
    public static async Task<string> SignedAsync(string algorithm, string kid, string clientId, string audience, Func<byte[], Task<byte[]>> sign)
    {
        var input = SigningInput(new { alg = algorithm, kid, typ = "JWT" }, clientId, audience);
        return $"{input}.{Base64UrlEncoder.Encode(await sign(Encoding.ASCII.GetBytes(input)))}";
    }

    /// <summary>An unsigned assertion (<c>alg: none</c>, empty signature).</summary>
    public static string Unsigned(string kid, string clientId, string audience)
        => $"{SigningInput(new { alg = "none", kid, typ = "JWT" }, clientId, audience)}.";

    /// <summary>An HS256 assertion with <paramref name="secret"/> as the HMAC key (an attacker would use the public key).</summary>
    public static string Hs256(byte[] secret, string kid, string clientId, string audience)
        => Build(new { alg = "HS256", kid, typ = "JWT" }, clientId, audience, input => HMACSHA256.HashData(secret, input));

    /// <summary>The realm's issuer as Keycloak reports it: the audience it expects (design §5).</summary>
    public static async Task<string> IssuerAsync(KeycloakFixture fixture, string realm)
    {
        using var client = fixture.CreateHttpClient();
        var document = await client.GetFromJsonAsync<JsonElement>($"{fixture.BaseUrl}/realms/{realm}/.well-known/openid-configuration");
        return document.GetProperty("issuer").GetString()!;
    }

    /// <summary>Client credentials as <paramref name="clientId"/> with <paramref name="assertion"/>.</summary>
    public static Dictionary<string, string> ClientCredentials(string clientId, string assertion) => new()
    {
        ["grant_type"] = "client_credentials",
        ["client_id"] = clientId,
        ["client_assertion_type"] = AssertionType,
        ["client_assertion"] = assertion
    };

    /// <summary>
    /// A code exchange with a code that does not exist: Keycloak authenticates the client first, so
    /// <c>invalid_grant</c> means the client was accepted and <c>invalid_client</c> that it was refused.
    /// </summary>
    public static Dictionary<string, string> UnknownCode(string clientId, string assertion) => new()
    {
        ["grant_type"] = "authorization_code",
        ["code"] = "no-such-code",
        ["redirect_uri"] = KeycloakFixture.AppRedirectUri,
        ["code_verifier"] = new string('a', 43),
        ["client_id"] = clientId,
        ["client_assertion_type"] = AssertionType,
        ["client_assertion"] = assertion
    };

    /// <summary>POSTs <paramref name="form"/> to <paramref name="realm"/>'s token endpoint; the status and body.</summary>
    public static async Task<TokenResponse> PostTokenAsync(KeycloakFixture fixture, string realm, IReadOnlyDictionary<string, string> form)
    {
        using var client = fixture.CreateHttpClient();
        using var response = await client.PostAsync(
            $"{fixture.BaseUrl}/realms/{realm}/{KeycloakClientAuthentication.TokenEndpoint}", new FormUrlEncodedContent(form));
        return new TokenResponse(response.StatusCode, await response.Content.ReadAsStringAsync());
    }

    private static string Build(object header, string clientId, string audience, Func<byte[], byte[]> sign)
    {
        var input = SigningInput(header, clientId, audience);
        return $"{input}.{Base64UrlEncoder.Encode(sign(Encoding.ASCII.GetBytes(input)))}";
    }

    private static string SigningInput(object header, string clientId, string audience)
    {
        var issuedAt = DateTimeOffset.UtcNow.AddSeconds(-5);
        var claims = new
        {
            iss = clientId,
            sub = clientId,
            aud = audience,
            jti = ClientKeyMaterial.NewKid(),
            iat = issuedAt.ToUnixTimeSeconds(),
            exp = issuedAt.AddSeconds(60).ToUnixTimeSeconds()
        };
        return $"{Base64UrlEncoder.Encode(JsonSerializer.SerializeToUtf8Bytes(header))}.{Base64UrlEncoder.Encode(JsonSerializer.SerializeToUtf8Bytes(claims))}";
    }
}

/// <summary>What Keycloak's token endpoint answered.</summary>
/// <param name="Status">The HTTP status.</param>
/// <param name="Body">The body.</param>
internal sealed record TokenResponse(HttpStatusCode Status, string Body)
{
    /// <summary>Whether Keycloak refused the client's authentication, as the API detects it.</summary>
    public bool IsInvalidClient => KeycloakClientAuthentication.IsInvalidClient(Status, Body);

    /// <summary>The OAuth <c>error</c>, or null.</summary>
    public string? Error
    {
        get
        {
            try
            {
                using var document = JsonDocument.Parse(Body);
                return document.RootElement.TryGetProperty("error", out var error) ? error.GetString() : null;
            }
            catch (JsonException)
            {
                return null;
            }
        }
    }

    /// <inheritdoc />
    public override string ToString() => $"{(int)Status} {Body}";
}
