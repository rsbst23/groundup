namespace GroundUp.Security.Performance.Model;

/// <summary>A secured record (an issue, a document): its scope and its access key (a container's id, its own id, or none).</summary>
public sealed class PerfRecord
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public Guid ScopeId { get; set; }
    public Guid? AccessKey { get; set; }
    public string Title { get; set; } = string.Empty;
    public int Priority { get; set; }
    public DateTime CreatedAt { get; set; }
}
