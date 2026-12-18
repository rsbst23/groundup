using System.Text.Json.Serialization;

namespace GroundUp.Auth.Core.Dtos;

/// <summary>
/// A public signing key as a JSON Web Key (RFC 7517), the form identity providers publish and read (GU-143).
/// EC keys carry <see cref="Crv"/>, <see cref="X"/> and <see cref="Y"/>; RSA keys <see cref="N"/> and <see cref="E"/>.
/// Never holds private key members.
/// </summary>
/// <param name="Kty">The key type: <c>EC</c> or <c>RSA</c>.</param>
/// <param name="Kid">The key id; null until the key is given one.</param>
/// <param name="Alg">The JWS algorithm the key is for.</param>
/// <param name="Crv">The EC curve (<c>P-256</c>).</param>
/// <param name="X">The EC x coordinate, base64url.</param>
/// <param name="Y">The EC y coordinate, base64url.</param>
/// <param name="N">The RSA modulus, base64url.</param>
/// <param name="E">The RSA public exponent, base64url.</param>
public sealed record JsonWebKeyDto(
    [property: JsonPropertyName("kty")] string Kty,
    [property: JsonPropertyName("kid")] string? Kid,
    [property: JsonPropertyName("alg")] string Alg,
    [property: JsonPropertyName("crv")] string? Crv = null,
    [property: JsonPropertyName("x")] string? X = null,
    [property: JsonPropertyName("y")] string? Y = null,
    [property: JsonPropertyName("n")] string? N = null,
    [property: JsonPropertyName("e")] string? E = null)
{
    /// <summary>The key's use: always <c>sig</c>.</summary>
    [JsonPropertyName("use")]
    public string Use => "sig";
}
