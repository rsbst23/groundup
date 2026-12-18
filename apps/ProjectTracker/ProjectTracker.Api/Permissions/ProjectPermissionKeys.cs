namespace ProjectTracker.Api.Permissions;

/// <summary>
/// Project Tracker's permission keys (GU-113), by the GroundUp convention <c>module.resource.operation</c>:
/// module <c>projects</c>, resources <c>projects</c> and <c>issues</c> (GU-92). A key is added with the code that enforces it.
/// The names are the web app's (<c>ProjectPermissionKeys</c> in <c>permissions.ts</c>), compared by a test.
/// </summary>
public static class ProjectPermissionKeys
{
    /// <summary>Open a project and read its details.</summary>
    public const string ProjectsRead = "projects.projects.read";

    /// <summary>Create a project in an organization.</summary>
    public const string ProjectsCreate = "projects.projects.create";

    /// <summary>Change a project's name, key, description and access level.</summary>
    public const string ProjectsUpdate = "projects.projects.update";

    /// <summary>Delete a project.</summary>
    public const string ProjectsDelete = "projects.projects.delete";

    /// <summary>Read a project's issues.</summary>
    public const string IssuesRead = "projects.issues.read";

    /// <summary>Create issues in a project.</summary>
    public const string IssuesCreate = "projects.issues.create";

    /// <summary>Change an issue's fields.</summary>
    public const string IssuesUpdate = "projects.issues.update";

    /// <summary>Delete an issue.</summary>
    public const string IssuesDelete = "projects.issues.delete";
}