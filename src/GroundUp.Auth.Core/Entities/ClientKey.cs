using GroundUp.Auth.Core.Enums;
using GroundUp.Core.Entities;

namespace GroundUp.Auth.Core.Entities;

/// <summary>
/// A key the API proves its identity with when it calls the identity provider (GU-143): it signs a short assertion
/// (<c>private_key_jwt</c>, RFC 7523) and the identity provider checks it against the public keys published on each
/// client. Rows are never deleted: a Retired row stays as the audit trail, without key material.
/// </summary>
public sealed class ClientKey : BaseEntity, IAuditable
{
    /// <summary>The key id (<c>kid</c>): random, not derived from the key; what the identity provider and logs see.</summary>
    public string Kid { get; set; } = string.Empty;

    /// <summary>Which clients the key signs for.</summary>
    public ClientKeyPurpose Purpose { get; set; }

    /// <summary>The name of the <c>IClientKeyProvider</c> that holds the private key (<c>database</c>).</summary>
    public string Provider { get; set; } = string.Empty;

    /// <summary>
    /// The provider's handle to the private key: for the database provider, the encrypted PKCS#8 key; for a key
    /// service, its key id. Null once Retired (erased).
    /// </summary>
    public string? ProviderReference { get; set; }

    /// <summary>The JWS algorithm (<see cref="ClientKeyAlgorithms"/>).</summary>
    public string Algorithm { get; set; } = string.Empty;

    /// <summary>The public key as a JWK (JSON), with its <c>kid</c>, <c>alg</c> and <c>use</c>.</summary>
    public string PublicJwk { get; set; } = string.Empty;

    /// <summary>The RFC 7638 thumbprint of the public key: one key cannot be in use twice.</summary>
    public string Thumbprint { get; set; } = string.Empty;

    /// <summary>Where the key is in its life.</summary>
    public ClientKeyStatus Status { get; set; }

    /// <summary>Whether GroundUp generated the key or a System Admin imported it.</summary>
    public ClientKeyOrigin Origin { get; set; }

    /// <summary>When the key should be replaced (UTC).</summary>
    public DateTime RotationDueAt { get; set; }

    /// <summary>When every client was verified to carry the key (UTC); null until then.</summary>
    public DateTime? PublishedAt { get; set; }

    /// <summary>When the key became Active (UTC).</summary>
    public DateTime? ActivatedAt { get; set; }

    /// <summary>When the key became Retiring (UTC).</summary>
    public DateTime? RetiringAt { get; set; }

    /// <summary>When the key became Retired (UTC).</summary>
    public DateTime? RetiredAt { get; set; }

    /// <summary>On the Active key: when every client was last checked (UTC).</summary>
    public DateTime? LastVerifiedAt { get; set; }

    /// <summary>On the Active key: how many clients did not carry the published keys at the last check.</summary>
    public int? TargetsBehind { get; set; }

    /// <inheritdoc />
    public DateTime CreatedAt { get; set; }

    /// <inheritdoc />
    public string? CreatedBy { get; set; }

    /// <inheritdoc />
    public DateTime? UpdatedAt { get; set; }

    /// <inheritdoc />
    public string? UpdatedBy { get; set; }
}
