namespace GroundUp.Auth.Core.Enums;

/// <summary>
/// Where a client key is in its life (GU-143). The published keys of a purpose are its New, Active and Retiring keys.
/// </summary>
public enum ClientKeyStatus
{
    /// <summary>Being published to the clients; not used to sign yet. At most one per purpose.</summary>
    New = 0,

    /// <summary>Used to sign. Exactly one per purpose once set up.</summary>
    Active = 1,

    /// <summary>Still published, no longer used to sign, until the grace period ends.</summary>
    Retiring = 2,

    /// <summary>Removed from every client; its private key erased. Kept as the audit trail.</summary>
    Retired = 3
}
