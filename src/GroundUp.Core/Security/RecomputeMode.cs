namespace GroundUp.Core.Security;

/// <summary>When the effective grants follow a change of grants or containers (GU-40, D7).</summary>
public enum RecomputeMode
{
    /// <summary>In the same database write as the change.</summary>
    Immediate = 0,

    /// <summary>The changes wait until an admin applies them together, in the background.</summary>
    Deferred = 1,
}
