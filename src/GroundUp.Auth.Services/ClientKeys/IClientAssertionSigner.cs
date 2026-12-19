using GroundUp.Auth.Core.Enums;
using GroundUp.Core.Results;

namespace GroundUp.Auth.Services.ClientKeys;

/// <summary>
/// Signs the assertions the API proves its identity with when it calls the identity provider (GU-143,
/// <c>private_key_jwt</c>, RFC 7523). Every call returns a new assertion: the identity provider refuses one used
/// twice, so a retry must sign again.
/// </summary>
public interface IClientAssertionSigner
{
    /// <summary>
    /// A compact JWS signed with the Active key of <paramref name="purpose"/>: <c>iss</c> and <c>sub</c>
    /// <paramref name="clientId"/>, <c>aud</c> <paramref name="audience"/> (the realm's issuer), a new <c>jti</c>,
    /// valid 60 seconds. 503 <c>CLIENT_KEY_UNAVAILABLE</c> when there is no usable key.
    /// </summary>
    Task<OperationResult<string>> CreateAsync(
        ClientKeyPurpose purpose, string clientId, string audience, CancellationToken cancellationToken = default);

    /// <summary>
    /// Makes the next assertion of <paramref name="purpose"/> read the Active key from the database: call it when the
    /// identity provider refused an assertion, since another instance may have just rotated.
    /// </summary>
    void Invalidate(ClientKeyPurpose purpose);
}
