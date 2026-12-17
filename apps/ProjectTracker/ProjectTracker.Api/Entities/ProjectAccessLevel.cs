namespace ProjectTracker.Api.Entities;

/// <summary>
/// Who in the organization can open a project (GU-113, as Jira's access levels). Private: only people with a
/// role in the project. Limited: every member of the organization is a Project Viewer. Open: every member of
/// the organization is a Project Member.
/// </summary>
public enum ProjectAccessLevel
{
    /// <summary>Only people with a role in the project.</summary>
    Private = 0,

    /// <summary>Every member of the organization can open and read it.</summary>
    Limited = 1,

    /// <summary>Every member of the organization works in it.</summary>
    Open = 2
}
