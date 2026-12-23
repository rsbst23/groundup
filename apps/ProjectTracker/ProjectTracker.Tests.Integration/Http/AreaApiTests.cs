using System.Net;
using System.Text.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using ProjectTracker.Api.Entities;
using ProjectTracker.Api.Permissions;
using ProjectTracker.Tests.Integration.Fixtures;

namespace ProjectTracker.Tests.Integration.Http;

/// <summary>
/// GU-40: a project's areas over HTTP with the real permission checks: the tree in order, create, rename, move (not
/// inside itself, not to another project's area), names unique among siblings, delete refused while issues or areas are
/// inside, who may read and change them.
/// </summary>
[Collection("Auth")]
public sealed class AreaApiTests : OrganizationApiTestBase
{
    public AreaApiTests(ProjectTrackerAuthFactory fixture) : base(fixture)
    {
    }

    private async Task<Guid> CreateProjectAsync(Organization org, string key)
    {
        var response = await SendAsync(HttpMethod.Post, "/api/projects", org.AdminToken, new { name = $"Areas {key} {org.Suffix}", key });
        response.StatusCode.Should().Be(HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        return (await DataAsync(response)).GetProperty("id").GetGuid();
    }

    private async Task<Guid> CreateAreaAsync(Organization org, Guid projectId, string name, Guid? parentId = null)
    {
        var response = await SendAsync(HttpMethod.Post, $"/api/projects/{projectId}/areas", org.AdminToken, new { name, parentId });
        response.StatusCode.Should().Be(HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        return (await DataAsync(response)).GetProperty("id").GetGuid();
    }

    private async Task<List<JsonElement>> TreeAsync(Guid projectId, string token)
    {
        var response = await SendAsync(HttpMethod.Get, $"/api/projects/{projectId}/areas", token);
        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return (await DataAsync(response)).EnumerateArray().ToList();
    }

    private static string[] Names(IEnumerable<JsonElement> areas) => areas.Select(a => a.GetProperty("name").GetString()!).ToArray();

    [Fact]
    public async Task TheTree_ListsParentsBeforeTheirChildren_InOrder()
    {
        var org = await SeedOrganizationAsync();
        var projectId = await CreateProjectAsync(org, "ART");
        var backend = await CreateAreaAsync(org, projectId, "Backend");
        await CreateAreaAsync(org, projectId, "Frontend");
        await CreateAreaAsync(org, projectId, "Payments", backend);
        await CreateAreaAsync(org, projectId, "Accounts", backend);

        var tree = await TreeAsync(projectId, org.AdminToken);

        Names(tree).Should().Equal("Backend", "Payments", "Accounts", "Frontend");
        tree.Select(a => a.GetProperty("order").GetInt32()).Should().Equal(0, 0, 1, 1);
        tree[1].GetProperty("parentId").GetGuid().Should().Be(backend);
    }

    [Fact]
    public async Task RenameAndMove_ChangeTheArea_ButNeverInsideItself()
    {
        var org = await SeedOrganizationAsync();
        var projectId = await CreateProjectAsync(org, "ARM");
        var backend = await CreateAreaAsync(org, projectId, "Backend");
        var payments = await CreateAreaAsync(org, projectId, "Payments", backend);
        var frontend = await CreateAreaAsync(org, projectId, "Frontend");

        var renamed = await SendAsync(HttpMethod.Put, $"/api/projects/{projectId}/areas/{payments}", org.AdminToken, new { name = " Billing ", parentId = backend });
        var moved = await SendAsync(HttpMethod.Put, $"/api/projects/{projectId}/areas/{payments}", org.AdminToken, new { name = "Billing", parentId = frontend });
        var underItself = await SendAsync(HttpMethod.Put, $"/api/projects/{projectId}/areas/{frontend}", org.AdminToken, new { name = "Frontend", parentId = payments });
        var otherProject = await CreateProjectAsync(org, "ARO");
        var elsewhere = await CreateAreaAsync(org, otherProject, "Elsewhere");
        var toOtherProject = await SendAsync(HttpMethod.Put, $"/api/projects/{projectId}/areas/{frontend}", org.AdminToken, new { name = "Frontend", parentId = elsewhere });

        renamed.StatusCode.Should().Be(HttpStatusCode.OK, await renamed.Content.ReadAsStringAsync());
        (await DataAsync(renamed)).GetProperty("name").GetString().Should().Be("Billing");
        moved.StatusCode.Should().Be(HttpStatusCode.OK, await moved.Content.ReadAsStringAsync());
        underItself.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        toOtherProject.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        Names(await TreeAsync(projectId, org.AdminToken)).Should().Equal("Backend", "Frontend", "Billing");
    }

    [Fact]
    public async Task ANameIsUsedOnceAmongSiblings_WithoutCase()
    {
        var org = await SeedOrganizationAsync();
        var projectId = await CreateProjectAsync(org, "ARN");
        var backend = await CreateAreaAsync(org, projectId, "Backend");
        await CreateAreaAsync(org, projectId, "Api", backend);

        var top = await SendAsync(HttpMethod.Post, $"/api/projects/{projectId}/areas", org.AdminToken, new { name = "backend" });
        var sibling = await SendAsync(HttpMethod.Post, $"/api/projects/{projectId}/areas", org.AdminToken, new { name = "API", parentId = backend });
        var elsewhere = await SendAsync(HttpMethod.Post, $"/api/projects/{projectId}/areas", org.AdminToken, new { name = "Api" });
        var empty = await SendAsync(HttpMethod.Post, $"/api/projects/{projectId}/areas", org.AdminToken, new { name = "  " });

        top.StatusCode.Should().Be(HttpStatusCode.Conflict);
        sibling.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await ErrorCodeAsync(sibling)).Should().Be("AREA_NAME_TAKEN");
        elsewhere.StatusCode.Should().Be(HttpStatusCode.Created, "the same name at another level is fine");
        empty.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Delete_IsRefused_WhileIssuesOrAreasAreInside()
    {
        var org = await SeedOrganizationAsync();
        var projectId = await CreateProjectAsync(org, "ARD");
        var backend = await CreateAreaAsync(org, projectId, "Backend");
        var payments = await CreateAreaAsync(org, projectId, "Payments", backend);
        var empty = await CreateAreaAsync(org, projectId, "Empty");
        await using (var context = Fixture.CreateAppDbContext())
        {
            context.Issues.Add(new Issue { TenantId = org.TenantId, ProjectId = projectId, Number = 1, Title = "In payments", ReporterName = "Admin", AreaId = payments });
            await context.SaveChangesAsync();
        }

        var withChildren = await SendAsync(HttpMethod.Delete, $"/api/projects/{projectId}/areas/{backend}", org.AdminToken);
        var withIssues = await SendAsync(HttpMethod.Delete, $"/api/projects/{projectId}/areas/{payments}", org.AdminToken);
        var deleted = await SendAsync(HttpMethod.Delete, $"/api/projects/{projectId}/areas/{empty}", org.AdminToken);

        withChildren.StatusCode.Should().Be(HttpStatusCode.Conflict);
        withIssues.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await ErrorCodeAsync(withIssues)).Should().Be("AREA_NOT_EMPTY");
        deleted.StatusCode.Should().Be(HttpStatusCode.OK, await deleted.Content.ReadAsStringAsync());
        Names(await TreeAsync(projectId, org.AdminToken)).Should().Equal("Backend", "Payments");
    }

    [Fact]
    public async Task Delete_OfAnAreaWhoseIssuesWereDeleted_TakesThemOutOfIt()
    {
        var org = await SeedOrganizationAsync();
        var projectId = await CreateProjectAsync(org, "ARS");
        var area = await CreateAreaAsync(org, projectId, "Old");
        var issue = new Issue { TenantId = org.TenantId, ProjectId = projectId, Number = 1, Title = "Gone", ReporterName = "Admin", AreaId = area, IsDeleted = true };
        await using (var context = Fixture.CreateAppDbContext())
        {
            context.Issues.Add(issue);
            await context.SaveChangesAsync();
        }

        var deleted = await SendAsync(HttpMethod.Delete, $"/api/projects/{projectId}/areas/{area}", org.AdminToken);

        deleted.StatusCode.Should().Be(HttpStatusCode.OK, await deleted.Content.ReadAsStringAsync());
        await using var check = Fixture.CreateAppDbContext();
        (await check.Issues.IgnoreQueryFilters().SingleAsync(i => i.Id == issue.Id)).AreaId.Should().BeNull();
    }

    [Fact]
    public async Task Changes_NeedTheProjectsUpdatePermission_AndTheTreeItsIssuesRead()
    {
        var org = await SeedOrganizationAsync();
        var projectId = await CreateProjectAsync(org, "ARP");
        var area = await CreateAreaAsync(org, projectId, "Backend");
        // A private project the member is not in (the permission cache keeps answers, so not the same project before and after)
        var otherProject = await CreateProjectAsync(org, "ARQ");
        await GiveMemberRoleAsync(org, projectId, ProjectTrackerBuiltInRoles.MemberName);

        var outsiderTree = await SendAsync(HttpMethod.Get, $"/api/projects/{otherProject}/areas", org.MemberToken);
        var outsiderCreate = await SendAsync(HttpMethod.Post, $"/api/projects/{otherProject}/areas", org.MemberToken, new { name = "Mine" });
        var memberTree = await SendAsync(HttpMethod.Get, $"/api/projects/{projectId}/areas", org.MemberToken);
        var memberCreate = await SendAsync(HttpMethod.Post, $"/api/projects/{projectId}/areas", org.MemberToken, new { name = "Mine" });
        var memberRename = await SendAsync(HttpMethod.Put, $"/api/projects/{projectId}/areas/{area}", org.MemberToken, new { name = "Renamed" });
        var memberDelete = await SendAsync(HttpMethod.Delete, $"/api/projects/{projectId}/areas/{area}", org.MemberToken);

        outsiderTree.StatusCode.Should().Be(HttpStatusCode.NotFound);
        outsiderCreate.StatusCode.Should().Be(HttpStatusCode.NotFound);
        memberTree.StatusCode.Should().Be(HttpStatusCode.OK);
        memberCreate.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        memberRename.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        memberDelete.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }
}
