namespace GroundUp.Security.Core.Entities;

/// <summary>Where a waiting grant change is (see <see cref="AccessRecompute"/>).</summary>
public enum AccessRecomputeStatus
{
    /// <summary>Saved, not counted yet: the old effective grants still apply.</summary>
    Pending = 0,

    /// <summary>Being applied in the background.</summary>
    Applying = 1,

    /// <summary>Counted.</summary>
    Applied = 2,
}
