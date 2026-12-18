using FluentAssertions;
using GroundUp.Auth.Core.Permissions;
using GroundUp.Auth.Core.Roles;
using ProjectTracker.Api.Entities;
using ProjectTracker.Api.Permissions;
using ProjectTracker.Api.Scopes;

namespace ProjectTracker.Tests.Unit.Permissions;

/// <summary>
/// Project Tracker's own permissions and roles (GU-118, GU-113): every provider follows GroundUp's
/// convention and has its texts, and the roles name only keys that exist.
/// </summary>
public sealed class ProjectTrackerPermissionDefinitionsTests
{
    private static readonly PermissionCatalog Everything = new(
    [
        new AuthPermissionDefinitions(),
        new SettingsPermissionDefinitions(),
        new ProjectTrackerPermissionDefinitions()
    ]);

    [Fact]
    public void EveryProviderOfProjectTracker_FollowsTheConventionAndHasItsTexts()
    {
        var scan = PermissionProviderScanner.Scan([typeof(ProjectKeys).Assembly]);
        scan.Problems.Should().BeEmpty();
        scan.Providers.Should().ContainSingle(p => p is ProjectTrackerPermissionDefinitions);
    }

    [Fact]
    public void Definitions_AreTheProjectAndIssueKeys_EachWriteKeyRequiringItsRead()
    {
        var definitions = new ProjectTrackerPermissionDefinitions().GetDefinitions();

        definitions.Select(d => d.Key).Should().BeEquivalentTo(
            ProjectPermissionKeys.ProjectsRead, ProjectPermissionKeys.ProjectsCreate, ProjectPermissionKeys.ProjectsUpdate, ProjectPermissionKeys.ProjectsDelete,
            ProjectPermissionKeys.IssuesRead, ProjectPermissionKeys.IssuesCreate, ProjectPermissionKeys.IssuesUpdate, ProjectPermissionKeys.IssuesDelete);
        definitions.Where(d => d.Resource == "projects" && d.Key != ProjectPermissionKeys.ProjectsRead)
            .Should().OnlyContain(d => d.Requires.SequenceEqual(new[] { ProjectPermissionKeys.ProjectsRead }));
        definitions.Single(d => d.Key == ProjectPermissionKeys.IssuesRead).Requires.Should().Equal(ProjectPermissionKeys.ProjectsRead);
        definitions.Where(d => d.Resource == "issues" && d.Key != ProjectPermissionKeys.IssuesRead)
            .Should().OnlyContain(d => d.Requires.SequenceEqual(new[] { ProjectPermissionKeys.IssuesRead }));
        definitions.Should().OnlyContain(d => d.Module == "projects");
    }
    [Fact]
    public void EveryProviderOfBuiltInRoles_NamesOnlyKeysThatExist()
    {
        var scan = BuiltInRoleScanner.Scan([typeof(ProjectKeys).Assembly], Everything);

        scan.Problems.Should().BeEmpty();
        scan.Providers.Should().ContainSingle(p => p is ProjectTrackerBuiltInRoles);
    }

    [Fact]
    public void BuiltInRoles_AreViewerAndMember_AssignableAtProjects_BothReading()
    {
        var roles = new ProjectTrackerBuiltInRoles().GetDefinitions();
        var viewer = roles.Single(r => r.Name == ProjectTrackerBuiltInRoles.ViewerName);
        var member = roles.Single(r => r.Name == ProjectTrackerBuiltInRoles.MemberName);

        // GU-92: a Viewer reads issues; a Member also creates and changes them; deleting is the Project Admin's
        viewer.PermissionKeys.Should().BeEquivalentTo(ProjectPermissionKeys.ProjectsRead, ProjectPermissionKeys.IssuesRead);
        member.PermissionKeys.Should().BeEquivalentTo(
            ProjectPermissionKeys.ProjectsRead, ProjectPermissionKeys.IssuesRead, ProjectPermissionKeys.IssuesCreate, ProjectPermissionKeys.IssuesUpdate);

        roles.Select(r => r.Name).Should().BeEquivalentTo(ProjectTrackerBuiltInRoles.ViewerName, ProjectTrackerBuiltInRoles.MemberName);
        roles.Should().OnlyContain(r => r.AssignableLevelKey == ProjectScopeHierarchy.Key && r.PermissionKeys.Contains(ProjectPermissionKeys.ProjectsRead));
    }
}
