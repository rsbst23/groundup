namespace GroundUp.Tests.Host.Teams;

public class TeamDto
{
    public Guid Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }

    public string? Key { get; set; }
}
