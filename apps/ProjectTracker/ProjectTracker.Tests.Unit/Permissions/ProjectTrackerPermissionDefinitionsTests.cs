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
    public void Definitions_AreTheFourProjectKeys_EachRequiringRead()
    {
        var definitions = new ProjectTrackerPermissionDefinitions().GetDefinitions();

        definitions.Select(d => d.Key).Should().BeEquivalentTo(
            ProjectPermissionKeys.Read, ProjectPermissionKeys.Create, ProjectPermissionKeys.Update, ProjectPermissionKeys.Delete);
        definitions.Where(d => d.Key != ProjectPermissionKeys.Read).Should().OnlyContain(d => d.Requires.SequenceEqual(new[] { ProjectPermissionKeys.Read }));
        definitions.Should().OnlyContain(d => d.Module == "projects" && d.Resource == "projects");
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

        roles.Select(r => r.Name).Should().BeEquivalentTo(ProjectTrackerBuiltInRoles.ViewerName, ProjectTrackerBuiltInRoles.MemberName);
        roles.Should().OnlyContain(r => r.AssignableLevelKey == ProjectScopeHierarchy.Key && r.PermissionKeys.Contains(ProjectPermissionKeys.Read));
    }
}
