using FluentAssertions;
using GroundUp.Core.Scopes;
using Microsoft.EntityFrameworkCore;
using ProjectTracker.Api.Permissions;
using ProjectTracker.Tests.Integration.Fixtures;

namespace ProjectTracker.Tests.Integration.Permissions;

/// <summary>GU-113: Project Tracker's roles and permissions, seeded on Postgres through GroundUp's seeders.</summary>
[Collection("Auth")]
public sealed class ProjectRolesSeedingTests
{
    private readonly ProjectTrackerAuthFactory _fixture;

    public ProjectRolesSeedingTests(ProjectTrackerAuthFactory fixture)
    {
        _fixture = fixture;
    }

    [Fact]
    public async Task Permissions_TheFourProjectKeys_AreInTheCatalogue()
    {
        await using var context = _fixture.CreateAuthDbContext();

        var keys = await context.Permissions.Where(p => p.Module == "projects").Select(p => p.Key).OrderBy(k => k).ToListAsync();

        keys.Should().BeEquivalentTo(
            ProjectPermissionKeys.ProjectsCreate, ProjectPermissionKeys.ProjectsDelete, ProjectPermissionKeys.ProjectsRead, ProjectPermissionKeys.ProjectsUpdate,
            ProjectPermissionKeys.IssuesCreate, ProjectPermissionKeys.IssuesDelete, ProjectPermissionKeys.IssuesRead, ProjectPermissionKeys.IssuesUpdate);
    }

    [Theory]
    [InlineData(ProjectTrackerBuiltInRoles.ViewerName)]
    [InlineData(ProjectTrackerBuiltInRoles.MemberName)]
    public async Task Roles_ViewerAndMember_AreOwnedAtSystem_AssignableAtProjects_WithTheirKeys(string name)
    {
        await using var context = _fixture.CreateAuthDbContext();

        var role = await context.Roles.Include(r => r.RolePolicies).ThenInclude(rp => rp.Policy).ThenInclude(p => p.PolicyPermissions).ThenInclude(pp => pp.Permission)
            .SingleAsync(r => r.Name == name);

        role.OwnerScopeId.Should().Be(ScopeIds.System);
        role.IsBuiltIn.Should().BeFalse();
        await using var app = _fixture.CreateAppDbContext();
        var level = await app.Set<GroundUp.Core.Entities.Scopes.ScopeLevel>().SingleAsync(l => l.Id == role.AssignableLevelId);
        level.Key.Should().Be("project");
        var keys = role.RolePolicies.Single().Policy.PolicyPermissions.Select(pp => pp.Permission.Key).ToList();
        keys.Should().Contain(ProjectPermissionKeys.ProjectsRead).And.Contain(ProjectPermissionKeys.IssuesRead);
        keys.Should().NotContain(ProjectPermissionKeys.IssuesDelete, "deleting issues is the Project Admin's");
        (name == ProjectTrackerBuiltInRoles.MemberName).Should().Be(keys.Contains(ProjectPermissionKeys.IssuesUpdate));
    }
}
