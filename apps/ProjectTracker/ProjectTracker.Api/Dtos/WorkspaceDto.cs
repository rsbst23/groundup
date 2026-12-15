namespace ProjectTracker.Api.Dtos;

public class WorkspaceDto
{
    public Guid Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }

    /// <summary>The workspace's key (GU-117); left out on create, the suggestion from the name is used.</summary>
    public string? Key { get; set; }
}
