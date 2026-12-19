using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using GroundUp.Auth.Core.Dtos;

namespace GroundUp.Auth.Keycloak;

/// <summary>
/// How a Keycloak client carries the API's public keys (GU-143 design §6.2): signed-JWT client authentication
/// (<c>client-jwt</c>) with the keys inline in the client (<c>jwks.string</c>), so Keycloak never calls the API.
/// <c>token.endpoint.auth.signing.alg</c> is left unset, so during a switch of algorithm both published keys work;
/// Keycloak's <c>client-jwt</c> verifies only with the client's public keys, so this does not admit HMAC or
/// <c>none</c>.
/// </summary>
internal static class KeycloakClientKeys
{
    /// <summary>Keycloak's signed-JWT client authenticator.</summary>
    public const string SignedJwtAuthenticator = "client-jwt";

    private static readonly JsonSerializerOptions JwkJson = new() { DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull };

    /// <summary>The JWKS document of <paramref name="keys"/>: <c>{"keys":[...]}</c>, without empty members.</summary>
    public static string ToJwks(IEnumerable<JsonWebKeyDto> keys)
        => JsonSerializer.Serialize(new { keys = keys.ToList() }, JwkJson);

    /// <summary>Makes <paramref name="client"/> a confidential client that authenticates with signed JWTs against <paramref name="keys"/>.</summary>
    public static void Apply(JsonObject client, IEnumerable<JsonWebKeyDto> keys)
    {
        client["publicClient"] = false;
        client["clientAuthenticatorType"] = SignedJwtAuthenticator;
        var attributes = client["attributes"] as JsonObject ?? new JsonObject();
        client["attributes"] = attributes;
        attributes["use.jwks.url"] = "false";
        attributes["use.jwks.string"] = "true";
        attributes["jwks.string"] = ToJwks(keys);
    }

    /// <summary>
    /// The <c>kid</c>s <paramref name="client"/> accepts assertions from: none unless it authenticates with signed JWTs
    /// against inline keys (a client switched back to a secret by hand carries nothing).
    /// </summary>
    public static IReadOnlySet<string> ReadKids(JsonObject client)
    {
        var attributes = client["attributes"] as JsonObject;
        if (client["clientAuthenticatorType"]?.GetValue<string>() != SignedJwtAuthenticator
            || attributes?["use.jwks.string"]?.GetValue<string>() != "true"
            || attributes["jwks.string"]?.GetValue<string>() is not { Length: > 0 } jwks)
        {
            return new HashSet<string>();
        }

        try
        {
            return (JsonNode.Parse(jwks)?["keys"] as JsonArray ?? [])
                .Select(k => k?["kid"]?.GetValue<string>())
                .OfType<string>()
                .ToHashSet(StringComparer.Ordinal);
        }
        catch (JsonException)
        {
            return new HashSet<string>();
        }
    }
}
