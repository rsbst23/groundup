namespace GroundUp.Auth.Core.Enums;

/// <summary>
/// Whether a client that should carry the API's keys exists (GU-143).
/// </summary>
public enum ClientKeyTargetPresence
{
    /// <summary>The realm and the client exist.</summary>
    Present = 0,

    /// <summary>The realm exists, the client does not: it is behind until it is created.</summary>
    ClientMissing = 1,

    /// <summary>The realm does not exist. An enterprise realm deleted by hand is skipped with a warning (G12).</summary>
    RealmMissing = 2
}
