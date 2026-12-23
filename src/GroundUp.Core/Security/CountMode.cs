namespace GroundUp.Core.Security;

/// <summary>How a secured list counts its records (GU-40, design E10 and P3).</summary>
public enum CountMode
{
    /// <summary>The exact count.</summary>
    Exact = 0,

    /// <summary>Counts up to a cap and reports "more than" beyond it; for very large lists.</summary>
    Capped = 1,
}
