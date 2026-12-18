using GroundUp.Auth.Core.Roles;
using ProjectTracker.Api.Scopes;

namespace ProjectTracker.Api.Permissions;

/// <summary>
/// The roles Project Tracker defines for its projects (GU-113): Project Viewer and Project Member.
/// GroundUp keeps them in the database, owned at System, so every organization sees them as defined
/// above. The project's Administrator is GroundUp's built-in "Project Admin", which needs no definition.
/// Viewer reads the project and its issues; Member also creates and changes issues (GU-92).
/// </summary>
public sealed class ProjectTrackerBuiltInRoles : IBuiltInRoleProvider
{
    /// <summary>The name of the role that may open a project and read it.</summary>
    public const string ViewerName = "Project Viewer";

    /// <summary>The name of the role of a project's working members.</summary>
    public const string MemberName = "Project Member";

    /// <inheritdoc />
    public IReadOnlyList<BuiltInRoleDefinition> GetDefinitions() =>
    [
        new BuiltInRoleDefinition(
            ViewerName,
            "Can open a project and see what is in it, without changing anything.",
            ProjectScopeHierarchy.Key,
            [ProjectPermissionKeys.ProjectsRead, ProjectPermissionKeys.IssuesRead]),
        new BuiltInRoleDefinition(
            MemberName,
            "Works in a project: everything a Project Viewer can do, plus the work permissions the project's features add.",
            ProjectScopeHierarchy.Key,
            [ProjectPermissionKeys.ProjectsRead, ProjectPermissionKeys.IssuesRead, ProjectPermissionKeys.IssuesCreate, ProjectPermissionKeys.IssuesUpdate])
    ];
}
