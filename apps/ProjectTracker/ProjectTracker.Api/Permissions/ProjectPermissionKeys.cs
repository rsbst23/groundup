namespace ProjectTracker.Api.Permissions;

/// <summary>
/// Project Tracker's permission keys (GU-113), by the GroundUp convention <c>module.resource.operation</c>:
/// module <c>projects</c>, resource <c>projects</c>. A key is added with the code that enforces it.
/// </summary>
public static class ProjectPermissionKeys
{
    /// <summary>Open a project and read its details.</summary>
    public const string Read = "projects.projects.read";

    /// <summary>Create a project in an organization.</summary>
    public const string Create = "projects.projects.create";

    /// <summary>Change a project's name, key, description and access level.</summary>
    public const string Update = "projects.projects.update";

    /// <summary>Delete a project.</summary>
    public const string Delete = "projects.projects.delete";
}
