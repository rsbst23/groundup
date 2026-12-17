using GroundUp.Core.Entities;

namespace ProjectTracker.Api.Entities;

/// <summary>
/// A key a project has had (GU-113): <see cref="Project.Key"/> is the one in use (<see cref="IsCurrent"/>),
/// the others are its old keys, which keep working in addresses and cannot be taken by another project.
/// One unique index on (organization, key) guards both, so two requests cannot give the same key to two
/// projects. The rows are kept in step with the project by <c>ProjectTrackerDbContext</c> in the same save.
/// </summary>
public class ProjectKey : BaseEntity
{
    /// <summary>The organization the project is in (keys are unique in an organization).</summary>
    public Guid TenantId { get; set; }

    /// <summary>The project that has or had the key.</summary>
    public Guid ProjectId { get; set; }

    /// <summary>The project, when loaded.</summary>
    public Project? Project { get; set; }

    /// <summary>The key, in upper case.</summary>
    public string Key { get; set; } = string.Empty;

    /// <summary>Whether this is the project's key now.</summary>
    public bool IsCurrent { get; set; }
}
