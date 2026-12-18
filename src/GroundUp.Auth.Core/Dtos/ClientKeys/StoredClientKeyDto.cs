using GroundUp.Auth.Core.Enums;

namespace GroundUp.Auth.Core.Dtos;

/// <summary>
/// A client key as stored (GU-143), for the services that sign and rotate. Holds the provider's reference to the
/// private key, so it is never returned by an API; the administration endpoints use their own DTO without it.
/// </summary>
public sealed record StoredClientKeyDto
{
    /// <summary>The row id.</summary>
    public Guid Id { get; init; }

    /// <summary>The key id (<c>kid</c>).</summary>
    public required string Kid { get; init; }

    /// <summary>Which clients the key signs for.</summary>
    public ClientKeyPurpose Purpose { get; init; }

    /// <summary>The key provider's name.</summary>
    public required string Provider { get; init; }

    /// <summary>The provider's handle to the private key; null once erased.</summary>
    public string? ProviderReference { get; init; }

    /// <summary>The JWS algorithm.</summary>
    public required string Algorithm { get; init; }

    /// <summary>The public key as a JWK (JSON).</summary>
    public required string PublicJwk { get; init; }

    /// <summary>The RFC 7638 thumbprint of the public key.</summary>
    public required string Thumbprint { get; init; }

    /// <summary>Where the key is in its life.</summary>
    public ClientKeyStatus Status { get; init; }

    /// <summary>Generated or imported.</summary>
    public ClientKeyOrigin Origin { get; init; }

    /// <summary>When the key should be replaced (UTC).</summary>
    public DateTime RotationDueAt { get; init; }

    /// <summary>When every client was verified to carry it (UTC).</summary>
    public DateTime? PublishedAt { get; init; }

    /// <summary>When it became Active (UTC).</summary>
    public DateTime? ActivatedAt { get; init; }

    /// <summary>When it became Retiring (UTC).</summary>
    public DateTime? RetiringAt { get; init; }

    /// <summary>When it became Retired (UTC).</summary>
    public DateTime? RetiredAt { get; init; }

    /// <summary>On the Active key: the last check of every client (UTC).</summary>
    public DateTime? LastVerifiedAt { get; init; }

    /// <summary>On the Active key: clients behind at the last check.</summary>
    public int? TargetsBehind { get; init; }

    /// <summary>When the row was written (UTC).</summary>
    public DateTime CreatedAt { get; init; }
}
