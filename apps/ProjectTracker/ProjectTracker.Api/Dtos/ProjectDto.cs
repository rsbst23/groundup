using ProjectTracker.Api.Entities;

namespace ProjectTracker.Api.Dtos;

public class ProjectDto
{
    public Guid Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }

    /// <summary>The project's key (GU-117); left out on create, the suggestion from the name is used.</summary>
    public string? Key { get; set; }

    /// <summary>Who in the organization can open the project (GU-113); left out on create it is Private, left out on update it stays. Applied as the project's implicit role.</summary>
    public ProjectAccessLevel? AccessLevel { get; set; }
}
