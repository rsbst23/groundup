using System.Net;
using FluentAssertions;
using GroundUp.Auth.Core.Entities;
using GroundUp.Auth.Core.Enums;
using GroundUp.Core.Entities.Scopes;
using GroundUp.Core.Scopes;
using Microsoft.EntityFrameworkCore;
using ProjectTracker.Api.Permissions;
using ProjectTracker.Api.Services;
using ProjectTracker.Tests.Integration.Fixtures;

namespace ProjectTracker.Tests.Integration.Http;

/// <summary>
/// GU-113: the projects API with the real permission checks. Who may create (the key in the organization),
/// who may read, change and delete (the key at the project, or delegation in the organization), the list
/// of the projects a person may open, the unique name and key, and that one organization never sees
/// another's projects (tenant isolation, as the sample's data always had).
/// </summary>
[Collection("Auth")]
public sealed class ProjectApiTests : OrganizationApiTestBase
{
    private const string Endpoint = "/api/projects";

    public ProjectApiTests(ProjectTrackerAuthFactory fixture) : base(fixture)
    {
    }

    // ── helpers ──────────────────────────────────────────────────────────────

    private async Task<Guid> CreateAsAdminAsync(Organization org, string? name = null, string? key = null)
    {
        var response = await SendAsync(HttpMethod.Post, Endpoint, org.AdminToken, new { name = name ?? $"Project {Guid.NewGuid():N}", key });
        response.StatusCode.Should().Be(HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        return (await DataAsync(response)).GetProperty("id").GetGuid();
    }

    private async Task<Guid> ProjectLevelIdAsync()
    {
        await using var app = Fixture.CreateAppDbContext();
        return await app.Set<ScopeLevel>().Where(l => l.Key == "project").Select(l => l.Id).SingleAsync();
    }

    /// <summary>Gives the organization's plain member a membership in the project and the named built-in role there.</summary>
    private async Task GiveMemberRoleAsync(Organization org, Guid projectId, string roleName)
    {
        var projectLevelId = await ProjectLevelIdAsync();
        await using var context = Fixture.CreateAuthDbContext();
        var parent = await context.Memberships.SingleAsync(m => m.UserId == org.MemberId && m.ScopeId == org.TenantId);
        context.Memberships.Add(new Membership
        {
            UserId = org.MemberId,
            LevelId = projectLevelId,
            ScopeId = projectId,
            ParentMembershipId = parent.Id,
            Status = MembershipStatus.Active
        });
        var roleId = await context.Roles.Where(r => r.Name == roleName).Select(r => r.Id).SingleAsync();
        context.UserRoles.Add(new UserRole { UserId = org.MemberId, RoleId = roleId, LevelId = projectLevelId, ScopeId = projectId, Source = RoleAssignmentSource.Manual });
        await context.SaveChangesAsync();
    }

    /// <summary>A role owned by the organization, assignable at the organization, allowing one key; given to the plain member.</summary>
    private async Task GiveMemberKeyAtOrganizationAsync(Organization org, string key)
    {
        await using var context = Fixture.CreateAuthDbContext();
        var tenantLevelId = (await context.Memberships.FirstAsync(m => m.ScopeId == org.TenantId)).LevelId;
        var permissionId = await context.Permissions.Where(p => p.Key == key).Select(p => p.Id).SingleAsync();
        var policy = new Policy { Name = $"Policy {org.Suffix}", OwnerLevelId = tenantLevelId, OwnerScopeId = org.TenantId };
        var role = new Role
        {
            Name = $"Role {org.Suffix}",
            RoleType = RoleType.Custom,
            OwnerLevelId = tenantLevelId,
            OwnerScopeId = org.TenantId,
            AssignableLevelId = tenantLevelId
        };
        context.Policies.Add(policy);
        context.Roles.Add(role);
        context.PolicyPermissions.Add(new PolicyPermission { Policy = policy, PermissionId = permissionId, Effect = PermissionEffect.Allow });
        context.RolePolicies.Add(new RolePolicy { Role = role, Policy = policy });
        context.UserRoles.Add(new UserRole { UserId = org.MemberId, Role = role, LevelId = tenantLevelId, ScopeId = org.TenantId, Source = RoleAssignmentSource.Manual });
        await context.SaveChangesAsync();
    }

    private static async Task<List<string>> NamesAsync(HttpResponseMessage response)
        => (await DataAsync(response)).GetProperty("items").EnumerateArray().Select(i => i.GetProperty("name").GetString()!).ToList();

    // ── create ──────────────────────────────────────────────────────────────

    [Fact]
    public async Task Create_ByTenantAdmin_IsCreatedPrivate_AndTheCreatorIsItsProjectAdmin()
    {
        var org = await SeedOrganizationAsync();

        var response = await SendAsync(HttpMethod.Post, Endpoint, org.AdminToken, new { name = "Web Store", key = "web" });

        response.StatusCode.Should().Be(HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        var data = await DataAsync(response);
        data.GetProperty("key").GetString().Should().Be("WEB");
        data.GetProperty("accessLevel").GetInt32().Should().Be(0);
        await using var context = Fixture.CreateAuthDbContext();
        var projectId = data.GetProperty("id").GetGuid();
        (await context.UserRoles.CountAsync(r => r.UserId == org.AdminId && r.ScopeId == projectId && r.Role.Name == "Project Admin")).Should().Be(1);
    }

    [Fact]
    public async Task Create_ByAMemberWithoutTheKey_IsRefusedNamingTheKey_AndNothingIsSaved()
    {
        var org = await SeedOrganizationAsync();

        var response = await SendAsync(HttpMethod.Post, Endpoint, org.MemberToken, new { name = "Sneaky" });

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden, await response.Content.ReadAsStringAsync());
        (await ErrorCodeAsync(response)).Should().Be("PERMISSION_REQUIRED");
        (await BodyAsync(response)).GetProperty("errors").EnumerateArray().Select(e => e.GetString()).Should().Equal(ProjectPermissionKeys.Create);
        (await NamesAsync(await SendAsync(HttpMethod.Get, Endpoint, org.AdminToken))).Should().NotContain("Sneaky");
    }

    [Fact]
    public async Task Create_ByAMemberWhoseRoleHoldsTheKeyInTheOrganization_IsCreated()
    {
        var org = await SeedOrganizationAsync();
        await GiveMemberKeyAtOrganizationAsync(org, ProjectPermissionKeys.Create);

        var response = await SendAsync(HttpMethod.Post, Endpoint, org.MemberToken, new { name = "By a member" });

        response.StatusCode.Should().Be(HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Create_ANameTakenIgnoringCase_Conflict_WithTheNameField_ButFreeInAnotherOrganization()
    {
        var org = await SeedOrganizationAsync();
        var other = await SeedOrganizationAsync();
        await CreateAsAdminAsync(org, "Web Store", "WS");

        var again = await SendAsync(HttpMethod.Post, Endpoint, org.AdminToken, new { name = "web store", key = "WS2" });
        var elsewhere = await SendAsync(HttpMethod.Post, Endpoint, other.AdminToken, new { name = "Web Store", key = "WS" });

        again.StatusCode.Should().Be(HttpStatusCode.Conflict, await again.Content.ReadAsStringAsync());
        (await ErrorCodeAsync(again)).Should().Be(ProjectTrackerErrorCodes.NameTaken);
        (await BodyAsync(again)).GetProperty("fieldErrors").EnumerateArray().Select(f => f.GetProperty("field").GetString()).Should().Contain("name");
        elsewhere.StatusCode.Should().Be(HttpStatusCode.Created);
    }

    // ── read ────────────────────────────────────────────────────────────────

    [Fact]
    public async Task GetById_ByTenantAdmin_Ok_ByAMemberWithNoRoleInTheProject_NotFound()
    {
        var org = await SeedOrganizationAsync();
        var id = await CreateAsAdminAsync(org);

        var admin = await SendAsync(HttpMethod.Get, $"{Endpoint}/{id}", org.AdminToken);
        var member = await SendAsync(HttpMethod.Get, $"{Endpoint}/{id}", org.MemberToken);

        admin.StatusCode.Should().Be(HttpStatusCode.OK, await admin.Content.ReadAsStringAsync());
        member.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task GetById_ByAProjectViewer_Ok()
    {
        var org = await SeedOrganizationAsync();
        var id = await CreateAsAdminAsync(org);
        await GiveMemberRoleAsync(org, id, ProjectTrackerBuiltInRoles.ViewerName);

        var response = await SendAsync(HttpMethod.Get, $"{Endpoint}/{id}", org.MemberToken);

        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task GetById_InAnotherOrganization_NotFound()
    {
        var org = await SeedOrganizationAsync();
        var other = await SeedOrganizationAsync();
        var id = await CreateAsAdminAsync(org);

        var response = await SendAsync(HttpMethod.Get, $"{Endpoint}/{id}", other.AdminToken);

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    // ── update and delete ───────────────────────────────────────────────────

    [Fact]
    public async Task Update_ByAViewer_IsRefusedNamingTheKey_ByTenantAdmin_Ok()
    {
        var org = await SeedOrganizationAsync();
        var id = await CreateAsAdminAsync(org, "Original", "ORIG");
        var body = new { id, name = "Changed" };

        await GiveMemberRoleAsync(org, id, ProjectTrackerBuiltInRoles.ViewerName);
        var viewer = await SendAsync(HttpMethod.Put, $"{Endpoint}/{id}", org.MemberToken, body);
        var admin = await SendAsync(HttpMethod.Put, $"{Endpoint}/{id}", org.AdminToken, body);

        viewer.StatusCode.Should().Be(HttpStatusCode.Forbidden, await viewer.Content.ReadAsStringAsync());
        (await BodyAsync(viewer)).GetProperty("errors").EnumerateArray().Select(e => e.GetString()).Should().Equal(ProjectPermissionKeys.Update);
        admin.StatusCode.Should().Be(HttpStatusCode.OK, await admin.Content.ReadAsStringAsync());
        (await DataAsync(admin)).GetProperty("name").GetString().Should().Be("Changed");
    }

    [Fact]
    public async Task Update_ByAMemberWithNoRoleInTheProject_NotFound()
    {
        var org = await SeedOrganizationAsync();
        var id = await CreateAsAdminAsync(org);

        var response = await SendAsync(HttpMethod.Put, $"{Endpoint}/{id}", org.MemberToken, new { id, name = "Changed" });

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Update_ToAnotherProjectsName_Conflict()
    {
        var org = await SeedOrganizationAsync();
        await CreateAsAdminAsync(org, "Taken");
        var id = await CreateAsAdminAsync(org, "Mine");

        var response = await SendAsync(HttpMethod.Put, $"{Endpoint}/{id}", org.AdminToken, new { id, name = "TAKEN" });

        response.StatusCode.Should().Be(HttpStatusCode.Conflict, await response.Content.ReadAsStringAsync());
        (await ErrorCodeAsync(response)).Should().Be(ProjectTrackerErrorCodes.NameTaken);
    }

    [Fact]
    public async Task Delete_ByAViewer_IsRefused_ByTenantAdmin_RemovesItWithItsAccess()
    {
        var org = await SeedOrganizationAsync();
        var id = await CreateAsAdminAsync(org);
        await GiveMemberRoleAsync(org, id, ProjectTrackerBuiltInRoles.ViewerName);

        var viewer = await SendAsync(HttpMethod.Delete, $"{Endpoint}/{id}", org.MemberToken);
        var admin = await SendAsync(HttpMethod.Delete, $"{Endpoint}/{id}", org.AdminToken);

        viewer.StatusCode.Should().Be(HttpStatusCode.Forbidden, await viewer.Content.ReadAsStringAsync());
        admin.StatusCode.Should().Be(HttpStatusCode.OK, await admin.Content.ReadAsStringAsync());
        (await SendAsync(HttpMethod.Get, $"{Endpoint}/{id}", org.AdminToken)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        await using var context = Fixture.CreateAuthDbContext();
        (await context.Memberships.CountAsync(m => m.ScopeId == id)).Should().Be(0);
        (await context.UserRoles.CountAsync(r => r.ScopeId == id)).Should().Be(0);
    }

    // ── the list ────────────────────────────────────────────────────────────

    [Fact]
    public async Task List_ShowsEachPersonTheProjectsTheyMayOpen()
    {
        var org = await SeedOrganizationAsync();
        var shared = await CreateAsAdminAsync(org, "Shared");
        await CreateAsAdminAsync(org, "Hidden");
        await GiveMemberRoleAsync(org, shared, ProjectTrackerBuiltInRoles.ViewerName);

        var admin = await NamesAsync(await SendAsync(HttpMethod.Get, Endpoint, org.AdminToken));
        var member = await NamesAsync(await SendAsync(HttpMethod.Get, Endpoint, org.MemberToken));

        admin.Should().Equal("Hidden", "Shared");
        member.Should().Equal("Shared");
    }

    [Fact]
    public async Task List_SearchedByNameOrKey_AndPagedByName()
    {
        var org = await SeedOrganizationAsync();
        await CreateAsAdminAsync(org, "Bravo", "BRV");
        await CreateAsAdminAsync(org, "Alpha", "ALP");
        await CreateAsAdminAsync(org, "Charlie", "CHA");

        var all = await NamesAsync(await SendAsync(HttpMethod.Get, Endpoint, org.AdminToken));
        var byKey = await NamesAsync(await SendAsync(HttpMethod.Get, $"{Endpoint}?searchTerm=brv", org.AdminToken));
        var page = await SendAsync(HttpMethod.Get, $"{Endpoint}?pageNumber=2&pageSize=2", org.AdminToken);

        all.Should().Equal("Alpha", "Bravo", "Charlie");
        byKey.Should().Equal("Bravo");
        (await NamesAsync(page)).Should().Equal("Charlie");
        (await DataAsync(page)).GetProperty("totalRecords").GetInt32().Should().Be(3);
    }

    [Fact]
    public async Task List_NeverShowsAnotherOrganizationsProjects()
    {
        var org = await SeedOrganizationAsync();
        var other = await SeedOrganizationAsync();
        await CreateAsAdminAsync(org, "Mine");
        await CreateAsAdminAsync(other, "Theirs");

        (await NamesAsync(await SendAsync(HttpMethod.Get, Endpoint, org.AdminToken))).Should().Equal("Mine");
        (await NamesAsync(await SendAsync(HttpMethod.Get, Endpoint, other.AdminToken))).Should().Equal("Theirs");
    }
}
