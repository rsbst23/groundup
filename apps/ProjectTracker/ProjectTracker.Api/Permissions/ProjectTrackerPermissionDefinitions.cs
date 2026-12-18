using GroundUp.Auth.Core.Enums;
using GroundUp.Auth.Core.Permissions;

namespace ProjectTracker.Api.Permissions;

/// <summary>
/// The permissions of Project Tracker's projects (GU-113) and issues (GU-92). Each says what it allows, where it shows
/// up, what it does not include and what it is used with; the translator note gives a translator or an
/// LLM the meaning of each term. Registered with <c>AddPermissionDefinitions</c>, like GroundUp's own.
/// </summary>
public sealed class ProjectTrackerPermissionDefinitions : IPermissionDefinitionProvider
{
    private const string ListNote = "A permission's name and description, shown in lists and tooltips while someone builds a policy. ";
    private const string ProjectTerm = "\"Project\" is the container of a team's work, inside an organization, with its own people, roles and settings. ";
    private const string IssueTerm = "\"Issue\" is one piece of work in a project, such as a task or a bug, named by the project's key and a number (WEB-12). ";
    private const string KeyTerm = "Do not translate the permission key (for example projects.projects.read).";

    private static readonly IReadOnlyList<PermissionDefinition> Definitions =
    [
        new PermissionDefinition(
            ProjectPermissionKeys.ProjectsRead,
            "Read Projects",
            "Lets someone open a project they belong to and see its name, key, description and access level, in the project's own pages and in the Projects list. Does not allow creating, changing or deleting projects, or seeing projects they have no access to. Usually held with every other project permission.",
            ListNote + ProjectTerm + "\"Read\" means to view, not to change. " + KeyTerm,
            PermissionAccessLevel.Read,
            []),
        new PermissionDefinition(
            ProjectPermissionKeys.ProjectsCreate,
            "Create Projects",
            "Lets someone create a new project in an organization from the Create button, the sidebar or the Projects page, choosing its name, key, description and access level. They become the project's Administrator. Does not allow changing or deleting projects afterwards. Used in the organization, not inside a project. Usually held with Read Projects.",
            ListNote + ProjectTerm + "\"Administrator\" is the project's built-in Admin role and stays \"Project Admin\" in English. \"Access level\" says who in the organization can open the project. " + KeyTerm,
            PermissionAccessLevel.Write,
            [ProjectPermissionKeys.ProjectsRead]),
        new PermissionDefinition(
            ProjectPermissionKeys.ProjectsUpdate,
            "Update Projects",
            "Lets someone change a project's name, key, description and access level from Project settings. Changing the key keeps the old key working in links. Does not allow creating or deleting projects, or giving people roles in the project (Assign Roles). Usually held with Read Projects.",
            ListNote + ProjectTerm + "\"Key\" is the short capital-letter code of a project, such as WEB. \"Access level\" is Private, Limited or Open and says who in the organization can open the project. " + KeyTerm,
            PermissionAccessLevel.Write,
            [ProjectPermissionKeys.ProjectsRead]),
        new PermissionDefinition(
            ProjectPermissionKeys.ProjectsDelete,
            "Delete Projects",
            "Lets someone delete a project from Project settings after typing its key. Its members, roles, policies and settings values go with it. Does not allow creating or changing projects. Usually held with Read Projects.",
            ListNote + ProjectTerm + "\"Delete\" removes the project permanently. " + KeyTerm,
            PermissionAccessLevel.Write,
            [ProjectPermissionKeys.ProjectsRead]),
        new PermissionDefinition(
            ProjectPermissionKeys.IssuesRead,
            "Read Issues",
            "Lets someone see a project's issues: the list, an issue beside the list and on its own page, with its fields and who reported it. Does not allow creating, changing or deleting issues. Held at the project; usually held with Read Projects.",
            ListNote + ProjectTerm + IssueTerm + "\"Read\" means to view, not to change. " + KeyTerm,
            PermissionAccessLevel.Read,
            [ProjectPermissionKeys.ProjectsRead]),
        new PermissionDefinition(
            ProjectPermissionKeys.IssuesCreate,
            "Create Issues",
            "Lets someone create an issue in a project from Create in the top bar or the project's issue list. They become its reporter. Does not allow changing or deleting issues afterwards. Usually held with Read Issues.",
            ListNote + ProjectTerm + IssueTerm + "\"Reporter\" is the person who created the issue. " + KeyTerm,
            PermissionAccessLevel.Write,
            [ProjectPermissionKeys.IssuesRead]),
        new PermissionDefinition(
            ProjectPermissionKeys.IssuesUpdate,
            "Update Issues",
            "Lets someone change an issue's title, description, type, status, priority, assignee, estimate, story points, due date and flag. Does not allow deleting issues or changing who reported them. Usually held with Read Issues.",
            ListNote + ProjectTerm + IssueTerm + "\"Assignee\" is the person the issue is given to. " + KeyTerm,
            PermissionAccessLevel.Write,
            [ProjectPermissionKeys.IssuesRead]),
        new PermissionDefinition(
            ProjectPermissionKeys.IssuesDelete,
            "Delete Issues",
            "Lets someone delete an issue. It disappears from the project and its number is not given to another issue. Does not allow changing issues. Usually held by the project's administrators, with Read Issues.",
            ListNote + ProjectTerm + IssueTerm + "\"Delete\" removes the issue from every list. " + KeyTerm,
            PermissionAccessLevel.Write,
            [ProjectPermissionKeys.IssuesRead])
    ];

    /// <inheritdoc />
    public IReadOnlyList<PermissionDefinition> GetDefinitions() => Definitions;
}
