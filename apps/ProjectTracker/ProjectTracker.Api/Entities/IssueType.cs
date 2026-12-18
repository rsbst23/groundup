namespace ProjectTracker.Api.Entities;

/// <summary>What kind of work an issue is (GU-92); a number on the wire, labeled by the web app.</summary>
public enum IssueType
{
    Task = 0,
    Bug = 1,
    Story = 2,
    Epic = 3
}
