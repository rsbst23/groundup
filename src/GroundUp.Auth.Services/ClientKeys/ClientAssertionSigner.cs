using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using GroundUp.Auth.Core;
using GroundUp.Auth.Core.Abstractions;
using GroundUp.Auth.Core.Enums;
using GroundUp.Core.Results;
using Microsoft.Extensions.Logging;
using Microsoft.IdentityModel.Tokens;

namespace GroundUp.Auth.Services.ClientKeys;

/// <summary>
/// Builds and signs client assertions (GU-143 design §5). The JWS is built by hand, not with a token handler, because
/// the key's provider signs raw bytes: a key service never hands the key out. <c>iat</c> is 5 seconds in the past so
/// an identity provider whose clock is slightly behind does not see it in the future (G7).
/// </summary>
internal sealed class ClientAssertionSigner : IClientAssertionSigner
{
    /// <summary>How long an assertion is valid.</summary>
    public static readonly TimeSpan Lifetime = TimeSpan.FromSeconds(60);

    /// <summary>How far <c>iat</c> is set in the past.</summary>
    public static readonly TimeSpan Backdate = TimeSpan.FromSeconds(5);

    private readonly ActiveClientKeyCache _keys;
    private readonly IReadOnlyDictionary<string, IClientKeyProvider> _providers;
    private readonly TimeProvider _clock;
    private readonly ILogger<ClientAssertionSigner> _logger;

    /// <summary>
    /// Initializes a new instance of <see cref="ClientAssertionSigner"/>.
    /// </summary>
    public ClientAssertionSigner(
        ActiveClientKeyCache keys, IEnumerable<IClientKeyProvider> providers, TimeProvider clock, ILogger<ClientAssertionSigner> logger)
    {
        _keys = keys;
        _providers = providers.ToDictionary(p => p.Name, StringComparer.Ordinal);
        _clock = clock;
        _logger = logger;
    }

    /// <inheritdoc />
    public async Task<OperationResult<string>> CreateAsync(
        ClientKeyPurpose purpose, string clientId, string audience, CancellationToken cancellationToken = default)
    {
        var key = await _keys.GetActiveAsync(purpose, cancellationToken);
        if (key is null)
        {
            // Normal before setup (G1): the caller reports the failure where it matters
            _logger.LogDebug("No Active client key for {Purpose}", purpose);
            return Unavailable();
        }

        if (key.ProviderReference is null || !_providers.TryGetValue(key.Provider, out var provider))
        {
            _logger.LogWarning(
                "Client key {Kid} for {Purpose} cannot be used: its provider {Provider} is not registered or the key was erased",
                key.Kid, purpose, key.Provider);
            return Unavailable();
        }

        var issuedAt = _clock.GetUtcNow() - Backdate;
        var header = Base64UrlEncoder.Encode(JsonSerializer.SerializeToUtf8Bytes(new { alg = key.Algorithm, kid = key.Kid, typ = "JWT" }));
        var claims = Base64UrlEncoder.Encode(JsonSerializer.SerializeToUtf8Bytes(new
        {
            iss = clientId,
            sub = clientId,
            aud = audience,
            jti = ClientKeyMaterial.NewKid(),
            iat = issuedAt.ToUnixTimeSeconds(),
            exp = (issuedAt + Lifetime).ToUnixTimeSeconds()
        }));
        var signingInput = $"{header}.{claims}";

        byte[] signature;
        try
        {
            signature = await provider.SignAsync(key.ProviderReference, key.Algorithm, Encoding.ASCII.GetBytes(signingInput), cancellationToken);
        }
        catch (CryptographicException ex)
        {
            // The master key changed (G3) or the provider refused: no sign-in works until this is fixed
            _logger.LogError(ex, "Client key {Kid} for {Purpose} could not sign; if the master key changed, repair the Keycloak clients with a master admin's sign-in (POST /api/system/client-keys/repair)", key.Kid, purpose);
            _keys.Invalidate(purpose);
            return Unavailable();
        }

        return OperationResult<string>.Ok($"{signingInput}.{Base64UrlEncoder.Encode(signature)}");
    }

    /// <inheritdoc />
    public void Invalidate(ClientKeyPurpose purpose) => _keys.Invalidate(purpose);

    private static OperationResult<string> Unavailable() => OperationResult<string>.Fail(
        "The API's key for signing in to the identity provider is not available.", 503, AuthErrorCodes.ClientKeyUnavailable);
}
