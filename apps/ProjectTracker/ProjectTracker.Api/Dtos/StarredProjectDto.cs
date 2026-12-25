namespace ProjectTracker.Api.Dtos;

/// <summary>
/// A project the person starred (GU-122): its id, its key and name as they are now (never copied into the star), and
/// when it was starred.
/// </summary>
public sealed class StarredProjectDto
{
    public Guid ProjectId { get; set; }
    public string Key { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public DateTime StarredAt { get; set; }
}
