using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using ProjectTracker.Api.Permissions;
using ProjectTracker.Tests.Integration.Fixtures;

namespace ProjectTracker.Tests.Integration.Http;

/// <summary>
/// GU-92: the issues API with the real permission checks. Numbers per project (in order, under concurrency,
/// never reused), keys with the project's old keys, who may read, create, change and delete, the assignee
/// rule, soft delete, the entity events, tenant isolation, the project's delete, and the checks at the issue's
/// own project whatever scope the request names (G8, G9).
/// </summary>
[Collection("Auth")]
public sealed class IssueApiTests : OrganizationApiTestBase
{
    public IssueApiTests(ProjectTrackerAuthFactory fixture) : base(fixture)
    {
    }

    // ── helpers ──────────────────────────────────────────────────────────────

    private async Task<Guid> CreateProjectAsync(Organization org, string key, int accessLevel = 0)
    {
        var response = await SendAsync(HttpMethod.Post, "/api/projects", org.AdminToken, new { name = $"Project {key} {org.Suffix}", key, accessLevel });
        response.StatusCode.Should().Be(HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        return (await DataAsync(response)).GetProperty("id").GetGuid();
    }

    private Task<HttpResponseMessage> CreateIssueAsync(Guid projectId, string token, object? body = null)
        => SendAsync(HttpMethod.Post, $"/api/projects/{projectId}/issues", token, body ?? new { title = "An issue" });

    private async Task<JsonElement> CreateIssueAsAdminAsync(Organization org, Guid projectId, object? body = null)
    {
        var response = await CreateIssueAsync(projectId, org.AdminToken, body);
        response.StatusCode.Should().Be(HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        return await DataAsync(response);
    }

    private Task<HttpResponseMessage> SendInScopeAsync(HttpMethod method, string url, string token, string scope)
    {
        var request = new HttpRequestMessage(method, url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        request.Headers.Add("X-GroundUp-Scope", scope);
        return Client.SendAsync(request);
    }

    private static string[] FieldsOf(JsonElement body)
        => body.GetProperty("fieldErrors").EnumerateArray().Select(f => f.GetProperty("field").GetString()!).ToArray();

    // ── numbers and keys ─────────────────────────────────────────────────────

    [Fact]
    public async Task Create_NumbersCountUpPerProject_WithTheDefaults_AndTheCallerAsReporter()
    {
        var org = await SeedOrganizationAsync();
        var web = await CreateProjectAsync(org, "WEB");
        var app = await CreateProjectAsync(org, "APP");

        var first = await CreateIssueAsAdminAsync(org, web, new { title = "  First  " });
        var second = await CreateIssueAsAdminAsync(org, web);
        var other = await CreateIssueAsAdminAsync(org, app);

        first.GetProperty("key").GetString().Should().Be("WEB-1");
        first.GetProperty("title").GetString().Should().Be("First");
        first.GetProperty("type").GetInt32().Should().Be(0);
        first.GetProperty("status").GetInt32().Should().Be(0);
        first.GetProperty("priority").GetInt32().Should().Be(2);
        first.GetProperty("isFlagged").GetBoolean().Should().BeFalse();
        first.GetProperty("reporterId").GetGuid().Should().Be(org.AdminId);
        first.GetProperty("reporterName").GetString().Should().Be("test", "the test token has no name, so the email's name part is used");
        second.GetProperty("key").GetString().Should().Be("WEB-2");
        other.GetProperty("key").GetString().Should().Be("APP-1");
    }

    [Fact]
    public async Task Create_TenAtOnce_GetTenDifferentNumbers()
    {
        var org = await SeedOrganizationAsync();
        var projectId = await CreateProjectAsync(org, "RACE");

        var responses = await Task.WhenAll(Enumerable.Range(0, 10).Select(i => CreateIssueAsync(projectId, org.AdminToken, new { title = $"Race {i}" })));

        foreach (var response in responses)
            response.StatusCode.Should().Be(HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        var numbers = new List<int>();
        foreach (var response in responses)
            numbers.Add((await DataAsync(response)).GetProperty("number").GetInt32());
        numbers.Should().BeEquivalentTo(Enumerable.Range(1, 10));
    }

    [Fact]
    public async Task Delete_HidesTheIssueEverywhere_AndItsNumberIsNotReused()
    {
        var org = await SeedOrganizationAsync();
        var projectId = await CreateProjectAsync(org, "DEL");
        var issue = await CreateIssueAsAdminAsync(org, projectId);
        var id = issue.GetProperty("id").GetGuid();

        var deleted = await SendAsync(HttpMethod.Delete, "/api/issues/DEL-1", org.AdminToken);
        var byKey = await SendAsync(HttpMethod.Get, "/api/issues/DEL-1", org.AdminToken);
        var list = await DataAsync(await SendAsync(HttpMethod.Get, $"/api/projects/{projectId}/issues", org.AdminToken));
        var next = await CreateIssueAsAdminAsync(org, projectId);

        deleted.StatusCode.Should().Be(HttpStatusCode.OK, await deleted.Content.ReadAsStringAsync());
        byKey.StatusCode.Should().Be(HttpStatusCode.NotFound);
        list.GetProperty("totalRecords").GetInt32().Should().Be(0);
        next.GetProperty("key").GetString().Should().Be("DEL-2");
        await using var context = Fixture.CreateAppDbContext();
        (await context.Issues.IgnoreQueryFilters().SingleAsync(i => i.Id == id)).IsDeleted.Should().BeTrue("the row stays, soft-deleted");
    }

    [Fact]
    public async Task Get_ByKeyInAnyCase_AndByTheProjectsOldKey_CarriesTheCurrentKey()
    {
        var org = await SeedOrganizationAsync();
        var projectId = await CreateProjectAsync(org, "OLD");
        await CreateIssueAsAdminAsync(org, projectId);
        var renamed = await SendAsync(HttpMethod.Put, $"/api/projects/{projectId}", org.AdminToken, new { id = projectId, name = $"Renamed {org.Suffix}", key = "NEW" });
        renamed.StatusCode.Should().Be(HttpStatusCode.OK, await renamed.Content.ReadAsStringAsync());

        var lower = await SendAsync(HttpMethod.Get, "/api/issues/new-1", org.AdminToken);
        var old = await SendAsync(HttpMethod.Get, "/api/issues/OLD-1", org.AdminToken);
        var next = await CreateIssueAsAdminAsync(org, projectId);

        lower.StatusCode.Should().Be(HttpStatusCode.OK, await lower.Content.ReadAsStringAsync());
        (await DataAsync(old)).GetProperty("key").GetString().Should().Be("NEW-1");
        next.GetProperty("key").GetString().Should().Be("NEW-2", "the project's counter survives its update");
    }

    [Theory]
    [InlineData("WEB")]
    [InlineData("WEB-0")]
    [InlineData("WEB-99")]
    [InlineData("NOPE-1")]
    public async Task Get_NotAnIssuesKey_NotFound(string key)
    {
        var org = await SeedOrganizationAsync();
        var projectId = await CreateProjectAsync(org, "WEB");
        await CreateIssueAsAdminAsync(org, projectId);

        (await SendAsync(HttpMethod.Get, $"/api/issues/{key}", org.AdminToken)).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    // ── who may do what ──────────────────────────────────────────────────────

    [Fact]
    public async Task AProjectViewer_ReadsOnly()
    {
        var org = await SeedOrganizationAsync();
        var projectId = await CreateProjectAsync(org, "VIEW");
        await CreateIssueAsAdminAsync(org, projectId);
        await GiveMemberRoleAsync(org, projectId, ProjectTrackerBuiltInRoles.ViewerName);

        var list = await SendAsync(HttpMethod.Get, $"/api/projects/{projectId}/issues", org.MemberToken);
        var read = await SendAsync(HttpMethod.Get, "/api/issues/VIEW-1", org.MemberToken);
        var create = await CreateIssueAsync(projectId, org.MemberToken);
        var update = await SendAsync(HttpMethod.Put, "/api/issues/VIEW-1", org.MemberToken, new { title = "Changed" });
        var delete = await SendAsync(HttpMethod.Delete, "/api/issues/VIEW-1", org.MemberToken);

        list.StatusCode.Should().Be(HttpStatusCode.OK, await list.Content.ReadAsStringAsync());
        read.StatusCode.Should().Be(HttpStatusCode.OK);
        create.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await BodyAsync(create)).GetProperty("errors").EnumerateArray().Select(e => e.GetString()).Should().Equal(ProjectPermissionKeys.IssuesCreate);
        update.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        delete.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task AProjectMember_CreatesAndChanges_ButCannotDelete_TheProjectAdminCan()
    {
        var org = await SeedOrganizationAsync();
        var projectId = await CreateProjectAsync(org, "MEM");
        await GiveMemberRoleAsync(org, projectId, ProjectTrackerBuiltInRoles.MemberName);

        var create = await CreateIssueAsync(projectId, org.MemberToken, new { title = "By a member" });
        var update = await SendAsync(HttpMethod.Put, "/api/issues/MEM-1", org.MemberToken, new { title = "Changed", status = 1 });
        var memberDelete = await SendAsync(HttpMethod.Delete, "/api/issues/MEM-1", org.MemberToken);
        var adminDelete = await SendAsync(HttpMethod.Delete, "/api/issues/MEM-1", org.AdminToken);

        create.StatusCode.Should().Be(HttpStatusCode.Created, await create.Content.ReadAsStringAsync());
        (await DataAsync(create)).GetProperty("reporterId").GetGuid().Should().Be(org.MemberId);
        update.StatusCode.Should().Be(HttpStatusCode.OK, await update.Content.ReadAsStringAsync());
        (await DataAsync(update)).GetProperty("status").GetInt32().Should().Be(1);
        memberDelete.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await BodyAsync(memberDelete)).GetProperty("errors").EnumerateArray().Select(e => e.GetString()).Should().Equal(ProjectPermissionKeys.IssuesDelete);
        adminDelete.StatusCode.Should().Be(HttpStatusCode.OK, await adminDelete.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task ACustomRole_GetsWhatItsKeysAllow()
    {
        var org = await SeedOrganizationAsync();
        var projectId = await CreateProjectAsync(org, "CUS");
        await CreateIssueAsAdminAsync(org, projectId);
        await GiveMemberCustomRoleAtProjectAsync(org, projectId, ProjectPermissionKeys.ProjectsRead, ProjectPermissionKeys.IssuesRead, ProjectPermissionKeys.IssuesDelete);

        var update = await SendAsync(HttpMethod.Put, "/api/issues/CUS-1", org.MemberToken, new { title = "Changed" });
        var delete = await SendAsync(HttpMethod.Delete, "/api/issues/CUS-1", org.MemberToken);

        update.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        delete.StatusCode.Should().Be(HttpStatusCode.OK, await delete.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task SomeoneWithNoRoleInTheProject_GetsNotFoundForEverything()
    {
        var org = await SeedOrganizationAsync();
        var projectId = await CreateProjectAsync(org, "HID");
        await CreateIssueAsAdminAsync(org, projectId);

        (await SendAsync(HttpMethod.Get, $"/api/projects/{projectId}/issues", org.MemberToken)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await SendAsync(HttpMethod.Get, "/api/issues/HID-1", org.MemberToken)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await CreateIssueAsync(projectId, org.MemberToken)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await SendAsync(HttpMethod.Put, "/api/issues/HID-1", org.MemberToken, new { title = "x" })).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await SendAsync(HttpMethod.Delete, "/api/issues/HID-1", org.MemberToken)).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task AnotherOrganization_NeverSeesTheIssues_EvenWithTheSameProjectKey()
    {
        var org = await SeedOrganizationAsync();
        var other = await SeedOrganizationAsync();
        var projectId = await CreateProjectAsync(org, "ISO");
        await CreateProjectAsync(other, "ISO");
        await CreateIssueAsAdminAsync(org, projectId);

        (await SendAsync(HttpMethod.Get, "/api/issues/ISO-1", other.AdminToken)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await SendAsync(HttpMethod.Get, $"/api/projects/{projectId}/issues", other.AdminToken)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await CreateIssueAsync(projectId, other.AdminToken)).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task WithoutAnOrganization_TheTenantIsRequired()
    {
        var org = await SeedOrganizationAsync();
        var projectId = await CreateProjectAsync(org, "NOT");
        var tenantless = Fixture.GenerateTestToken(org.AdminId);

        var response = await SendAsync(HttpMethod.Get, $"/api/projects/{projectId}/issues", tenantless);

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await ErrorCodeAsync(response)).Should().Be("TENANT_REQUIRED");
    }

    [Fact]
    public async Task TheProjectsTab_AndTheOrganizations_ListTheSameIssues()
    {
        var org = await SeedOrganizationAsync();
        var projectId = await CreateProjectAsync(org, "TAB");
        await CreateIssueAsAdminAsync(org, projectId);

        var inProject = await SendInScopeAsync(HttpMethod.Get, $"/api/projects/{projectId}/issues", org.AdminToken, $"project:{projectId}");
        var inOrganization = await SendAsync(HttpMethod.Get, $"/api/projects/{projectId}/issues", org.AdminToken);

        inProject.StatusCode.Should().Be(HttpStatusCode.OK, await inProject.Content.ReadAsStringAsync());
        (await DataAsync(inProject)).GetProperty("totalRecords").GetInt32().Should().Be(1);
        (await DataAsync(inOrganization)).GetProperty("totalRecords").GetInt32().Should().Be(1);
    }

    [Fact]
    public async Task AnIssueOfAnotherProject_IsCheckedAtItsOwnProject_NotTheOneTheRequestNames()
    {
        // Two organizations, as permissions are cached per person: the roles are set before the first request
        async Task<HttpResponseMessage> ReadBsIssueFromAsTabAsync(bool readAtB)
        {
            var org = await SeedOrganizationAsync();
            var a = await CreateProjectAsync(org, "PA");
            var b = await CreateProjectAsync(org, "PB");
            await CreateIssueAsAdminAsync(org, b);
            await GiveMemberRoleAsync(org, a, ProjectTrackerBuiltInRoles.MemberName);
            if (readAtB)
                await GiveMemberRoleAsync(org, b, ProjectTrackerBuiltInRoles.ViewerName);
            return await SendInScopeAsync(HttpMethod.Get, "/api/issues/PB-1", org.MemberToken, $"project:{a}");
        }

        var withoutReadAtB = await ReadBsIssueFromAsTabAsync(readAtB: false);
        var withReadAtB = await ReadBsIssueFromAsTabAsync(readAtB: true);

        withoutReadAtB.StatusCode.Should().Be(HttpStatusCode.NotFound);
        withReadAtB.StatusCode.Should().Be(HttpStatusCode.OK, await withReadAtB.Content.ReadAsStringAsync());
    }

    // ── fields ───────────────────────────────────────────────────────────────

    [Fact]
    public async Task Create_InvalidFields_AreFieldErrors()
    {
        var org = await SeedOrganizationAsync();
        var projectId = await CreateProjectAsync(org, "VAL");

        var response = await CreateIssueAsync(projectId, org.AdminToken, new { title = " ", estimateHours = 1.25, storyPoints = 1001, priority = 9 });

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest, await response.Content.ReadAsStringAsync());
        FieldsOf(await BodyAsync(response)).Should().BeEquivalentTo("title", "estimateHours", "storyPoints", "priority");
    }

    [Fact]
    public async Task Update_ChangesTheFields_KeepsWhatWasLeftOut_AndTheServersFields()
    {
        var org = await SeedOrganizationAsync();
        var projectId = await CreateProjectAsync(org, "UPD");
        await CreateIssueAsAdminAsync(org, projectId, new { title = "Before", type = 1, priority = 0 });

        var response = await SendAsync(HttpMethod.Put, "/api/issues/upd-1", org.AdminToken, new
        {
            title = "After",
            description = "Details",
            status = 2,
            estimateHours = 2.5,
            storyPoints = 3,
            dueDate = "2027-01-31",
            isFlagged = true,
            number = 40,
            reporterName = "Someone else"
        });

        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        var data = await DataAsync(response);
        data.GetProperty("key").GetString().Should().Be("UPD-1");
        data.GetProperty("title").GetString().Should().Be("After");
        data.GetProperty("description").GetString().Should().Be("Details");
        data.GetProperty("type").GetInt32().Should().Be(1);
        data.GetProperty("priority").GetInt32().Should().Be(0, "Highest is stored as given, not replaced by a default");
        data.GetProperty("status").GetInt32().Should().Be(2);
        data.GetProperty("estimateHours").GetDecimal().Should().Be(2.5m);
        data.GetProperty("storyPoints").GetInt32().Should().Be(3);
        data.GetProperty("dueDate").GetString().Should().Be("2027-01-31");
        data.GetProperty("isFlagged").GetBoolean().Should().BeTrue();
        data.GetProperty("reporterName").GetString().Should().Be("test");
        data.GetProperty("updatedAt").ValueKind.Should().Be(JsonValueKind.String);
    }

    [Fact]
    public async Task Assignee_MustBeAnExplicitMemberOfTheProject()
    {
        var org = await SeedOrganizationAsync();
        // Limited: the organization's members can open it through the implicit role, without being members
        var projectId = await CreateProjectAsync(org, "ASG", accessLevel: 1);

        var notAMember = await CreateIssueAsync(projectId, org.AdminToken, new { title = "Assigned", assigneeId = org.MemberId });
        await GiveMemberRoleAsync(org, projectId, ProjectTrackerBuiltInRoles.ViewerName);
        var member = await CreateIssueAsync(projectId, org.AdminToken, new { title = "Assigned", assigneeId = org.MemberId });

        notAMember.StatusCode.Should().Be(HttpStatusCode.BadRequest, await notAMember.Content.ReadAsStringAsync());
        FieldsOf(await BodyAsync(notAMember)).Should().Equal("assigneeId");
        member.StatusCode.Should().Be(HttpStatusCode.Created, await member.Content.ReadAsStringAsync());
        (await DataAsync(member)).GetProperty("assigneeName").GetString().Should().Be("Member");
    }

    // ── events and the project's delete ─────────────────────────────────────

    [Fact]
    public async Task CreatingChangingAndDeleting_PublishTheEntityEvents()
    {
        var org = await SeedOrganizationAsync();
        var projectId = await CreateProjectAsync(org, "EVT");
        var id = (await CreateIssueAsAdminAsync(org, projectId)).GetProperty("id").GetGuid();

        await SendAsync(HttpMethod.Put, "/api/issues/EVT-1", org.AdminToken, new { title = "Changed" });
        await SendAsync(HttpMethod.Delete, "/api/issues/EVT-1", org.AdminToken);

        Fixture.IssueEvents.For(id).Should().Equal("created", "updated", "deleted");
    }

    [Fact]
    public async Task DeletingTheProject_RemovesItsIssuesForGood()
    {
        var org = await SeedOrganizationAsync();
        var projectId = await CreateProjectAsync(org, "GONE");
        await CreateIssueAsAdminAsync(org, projectId);
        await CreateIssueAsAdminAsync(org, projectId);
        await SendAsync(HttpMethod.Delete, "/api/issues/GONE-2", org.AdminToken);

        var deleted = await SendAsync(HttpMethod.Delete, $"/api/projects/{projectId}", org.AdminToken);

        deleted.StatusCode.Should().Be(HttpStatusCode.OK, await deleted.Content.ReadAsStringAsync());
        await using var context = Fixture.CreateAppDbContext();
        (await context.Issues.IgnoreQueryFilters().CountAsync(i => i.ProjectId == projectId)).Should().Be(0);
    }
}
