namespace GroundUp.Auth.Core.Enums;

/// <summary>
/// Who made a client key (GU-143).
/// </summary>
public enum ClientKeyOrigin
{
    /// <summary>GroundUp generated it; it is rotated automatically.</summary>
    Generated = 0,

    /// <summary>
    /// A System Admin of the deployment supplied it. GroundUp never rotates or deletes it on its own; it warns before
    /// its rotation date.
    /// </summary>
    Imported = 1
}
