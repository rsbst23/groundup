using System.Text.Json;
using GroundUp.Auth.Core.Dtos;
using GroundUp.Auth.Core.Enums;
using GroundUp.Auth.Data.Abstractions;

namespace GroundUp.Auth.Services.ClientKeys;

/// <summary>
/// The public keys a purpose's clients must carry right now (GU-143): its New, Active and Retiring keys, each with
/// its <c>kid</c>. Used when a client is created (an enterprise realm's app client, GU-69) and by the setup wizard,
/// so a new client starts in step with the rotation.
/// </summary>
public sealed class PublishedClientKeys
{
    private readonly IClientKeyRepository _keys;

    /// <summary>
    /// Initializes a new instance of <see cref="PublishedClientKeys"/>.
    /// </summary>
    public PublishedClientKeys(IClientKeyRepository keys)
    {
        _keys = keys;
    }

    /// <summary>The published keys of <paramref name="purpose"/>, oldest first; empty before the first key exists.</summary>
    public async Task<IReadOnlyList<JsonWebKeyDto>> ListAsync(ClientKeyPurpose purpose, CancellationToken cancellationToken = default)
        => ToJwks(await _keys.ListPublishedAsync(purpose, cancellationToken));

    /// <summary>The JWKS document of <paramref name="keys"/> (<c>{"keys":[...]}</c>, without empty members), as identity providers read it.</summary>
    public static string ToJwksDocument(IEnumerable<JsonWebKeyDto> keys)
        => JsonSerializer.Serialize(new { keys = keys.ToList() }, JwksJson);

    private static readonly JsonSerializerOptions JwksJson = new() { DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull };

    /// <summary>The public JWKs of stored keys.</summary>
    public static IReadOnlyList<JsonWebKeyDto> ToJwks(IEnumerable<StoredClientKeyDto> keys)
        => keys.Select(k => JsonSerializer.Deserialize<JsonWebKeyDto>(k.PublicJwk)!).ToList();
}
