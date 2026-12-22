namespace GroundUp.Audit;

/// <summary>The audit module's options (GU-39).</summary>
public sealed class AuditOptions
{
    /// <summary>How long entries are kept; null (the default) keeps them forever. When set, older entries are deleted once a day.</summary>
    public TimeSpan? Retention { get; set; }
}