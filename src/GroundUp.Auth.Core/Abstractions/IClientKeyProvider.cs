using GroundUp.Auth.Core.Enums;

namespace GroundUp.Auth.Core.Abstractions;

/// <summary>
/// Holds the private halves of the API's client keys and signs with them (GU-143). The keys table stores what each
/// key is and the provider's handle; the provider stores (or is) the key. GroundUp ships the <c>database</c>
/// provider; key services (AWS KMS, Azure Key Vault, HashiCorp Vault: GU-147 to GU-149) implement this interface in
/// their own packages, and a key is always signed by the provider named in its row.
/// </summary>
public interface IClientKeyProvider
{
    /// <summary>The provider's name, as in <c>auth.client-keys.provider</c> and the keys table.</summary>
    string Name { get; }

    /// <summary>Creates a key for <paramref name="algorithm"/> (<see cref="ClientKeyAlgorithms"/>).</summary>
    Task<ProviderKey> CreateAsync(string algorithm, CancellationToken cancellationToken = default);

    /// <summary>
    /// Takes over a private key a System Admin supplied (PKCS#8 DER, already checked for algorithm and size). A
    /// provider that cannot import throws <see cref="NotSupportedException"/>.
    /// </summary>
    Task<ProviderKey> ImportAsync(ReadOnlyMemory<byte> pkcs8, string algorithm, CancellationToken cancellationToken = default);

    /// <summary>
    /// Signs <paramref name="data"/> and returns the signature in JWS form: for ES256 the 64-byte <c>r‖s</c>
    /// (IEEE P1363), for PS256 the RSA-PSS signature (SHA-256, salt length 32).
    /// </summary>
    Task<byte[]> SignAsync(string providerReference, string algorithm, ReadOnlyMemory<byte> data, CancellationToken cancellationToken = default);

    /// <summary>
    /// Called when a key is retired: forgets any copy held in memory and, for a key service, schedules deletion of a
    /// key GroundUp created. An imported key is never deleted from a key service.
    /// </summary>
    Task EraseAsync(string providerReference, ClientKeyOrigin origin, CancellationToken cancellationToken = default);
}
