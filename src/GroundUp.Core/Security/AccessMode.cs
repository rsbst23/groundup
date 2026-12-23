namespace GroundUp.Core.Security;

/// <summary>How a secured type's records are restricted at a scope (GU-40, D8).</summary>
public enum AccessMode
{
    /// <summary>Feature permissions only: the record filter adds nothing.</summary>
    Off = 0,

    /// <summary>A record is visible unless one of the person's roles is denied on its container or itself.</summary>
    Implied = 1,

    /// <summary>A record needs an Allow for one of the person's roles, and no Deny.</summary>
    Explicit = 2,
}
