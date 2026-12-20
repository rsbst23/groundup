namespace GroundUp.Auth.Core.Dtos;

/// <summary>
/// A private key the deployment supplies for signing in to the identity provider (GU-143 design §7). Never logged;
/// the response carries only the key's id, algorithm and public key.
/// </summary>
/// <param name="PrivateKeyPem">PEM <c>PRIVATE KEY</c> (PKCS#8, unencrypted): P-256 for ES256, RSA of at least 3072 bits for PS256.</param>
public sealed record ImportClientKeyDto(string? PrivateKeyPem)
{
    /// <summary>Never prints the key (records print every member by default).</summary>
    public override string ToString() => $"{nameof(ImportClientKeyDto)} {{ PrivateKeyPem = *** }}";
}
