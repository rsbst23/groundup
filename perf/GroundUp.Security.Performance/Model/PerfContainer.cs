namespace GroundUp.Security.Performance.Model;

/// <summary>A container of the app (a Discover level, a Project Tracker area): its parent and scope.</summary>
public sealed class PerfContainer
{
    public Guid Id { get; set; }
    public Guid ScopeId { get; set; }
    public Guid? ParentId { get; set; }
}
