using System.Net;
using System.Text.Json;
using FluentAssertions;
using GroundUp.Auth.Core.Entities;
using GroundUp.Auth.Core.Enums;
using GroundUp.Events.Outbox;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ProjectTracker.Api.Entities;
using ProjectTracker.Api.Permissions;
using ProjectTracker.Tests.Integration.Fixtures;

namespace ProjectTracker.Tests.Integration.Http;

/// <summary>
/// GU-40, the story of BUILD_PHASES.md through the API: WEB has the areas Frontend, Backend › Payments and Security ›
/// Vulnerabilities and Pen tests, in Explicit mode, one issue in each and one without an area. Project Member
/// (Developer) has <i>Issue worker</i> on Frontend and Backend; Security team has it on Security and <i>No update</i>
/// on Pen tests; Contractor has <i>Read only</i> on Frontend. Dana is a Project Member, Sam a Project Member and in
/// Security team, Carl a Contractor, Ann the Tenant Admin who made the project (its Project Admin, with no grant).
/// Lists, single issues, History, changes, moves, the assignee rule (Q3), For You and the Audit log follow the grants.
/// </summary>
[Collection("Auth")]
public sealed class ObjectSecurityApiTests : OrganizationApiTestBase
{
    private const string NoArea = "No area";

    public ObjectSecurityApiTests(ProjectTrackerAuthFactory fixture) : base(fixture)
    {
    }

    private sealed record Story(
        Organization Org,
        Guid ProjectId,
        Guid Dana,
        Guid Sam,
        Guid Carl,
        Guid SecurityTeam,
        Guid Contractor,
        Guid ReadOnly,
        Dictionary<string, Guid> Areas,
        Dictionary<string, string> Keys)
    {
        public string Ann => Org.AdminToken;
    }

    // ── the world ────────────────────────────────────────────────────────────

    private async Task<Story> SeedAsync()
    {
        var org = await SeedOrganizationAsync();
        var created = await SendAsync(HttpMethod.Post, "/api/projects", org.AdminToken, new { name = $"Web {org.Suffix}", key = "WEB" });
        created.StatusCode.Should().Be(HttpStatusCode.Created, await created.Content.ReadAsStringAsync());
        var projectId = (await DataAsync(created)).GetProperty("id").GetGuid();

        var areas = new Dictionary<string, Guid>();
        foreach (var (name, parent) in new[]
        {
            ("Frontend", (string?)null), ("Backend", null), ("Payments", "Backend"),
            ("Security", null), ("Vulnerabilities", "Security"), ("Pen tests", "Security"),
        })
        {
            var area = await SendAsync(HttpMethod.Post, $"/api/projects/{projectId}/areas", org.AdminToken,
                new { name, parentId = parent is null ? (Guid?)null : areas[parent] });
            area.StatusCode.Should().Be(HttpStatusCode.Created, await area.Content.ReadAsStringAsync());
            areas[name] = (await DataAsync(area)).GetProperty("id").GetGuid();
        }

        // One issue per area and one without, written directly: Ann has no grant to put issues in the areas
        var keys = new Dictionary<string, string>();
        await using (var app = Fixture.CreateAppDbContext())
        {
            var number = 0;
            foreach (var name in new[] { NoArea }.Concat(areas.Keys))
            {
                number++;
                app.Issues.Add(new Issue
                {
                    TenantId = org.TenantId, ProjectId = projectId, Number = number, Title = name, ReporterName = "Ann",
                    ReporterId = org.AdminId, AreaId = name == NoArea ? null : areas[name],
                });
                keys[name] = $"WEB-{number}";
            }

            await app.SaveChangesAsync();
            await app.Projects.Where(p => p.Id == projectId).ExecuteUpdateAsync(s => s.SetProperty(p => p.LastIssueNumber, number));
        }

        var projectLevel = await ProjectLevelIdAsync();
        Guid member, securityTeam, contractor, worker, noUpdate, readOnly, dana, sam, carl;
        await using (var auth = Fixture.CreateAuthDbContext())
        {
            var tenantLevel = await auth.Memberships.Where(m => m.UserId == org.AdminId && m.ScopeId == org.TenantId).Select(m => m.LevelId).SingleAsync();
            var permissions = await auth.Permissions.ToDictionaryAsync(p => p.Key, p => p.Id);
            Policy PolicyOf(string name, PermissionEffect effect, params string[] permissionKeys)
            {
                var policy = new Policy { Name = $"{name} {org.Suffix}", OwnerLevelId = tenantLevel, OwnerScopeId = org.TenantId };
                auth.Policies.Add(policy);
                foreach (var key in permissionKeys)
                    auth.PolicyPermissions.Add(new PolicyPermission { Policy = policy, PermissionId = permissions[key], Effect = effect });
                return policy;
            }

            Role RoleOf(string name, Policy? policy)
            {
                var role = new Role
                {
                    Name = $"{name} {org.Suffix}", RoleType = RoleType.Custom, OwnerLevelId = tenantLevel, OwnerScopeId = org.TenantId, AssignableLevelId = projectLevel,
                };
                auth.Roles.Add(role);
                if (policy is not null)
                    auth.RolePolicies.Add(new RolePolicy { Role = role, Policy = policy });
                return role;
            }

            var workerPolicy = PolicyOf("Issue worker", PermissionEffect.Allow,
                ProjectPermissionKeys.IssuesRead, ProjectPermissionKeys.IssuesCreate, ProjectPermissionKeys.IssuesUpdate, ProjectPermissionKeys.IssuesDelete);
            var noUpdatePolicy = PolicyOf("No update", PermissionEffect.Deny, ProjectPermissionKeys.IssuesUpdate);
            var readOnlyPolicy = PolicyOf("Read only", PermissionEffect.Allow, ProjectPermissionKeys.IssuesRead);
            var contractorFeatures = PolicyOf("Contractor features", PermissionEffect.Allow, ProjectPermissionKeys.ProjectsRead, ProjectPermissionKeys.IssuesRead);
            var securityRole = RoleOf("Security team", null);
            var contractorRole = RoleOf("Contractor", contractorFeatures);
            await auth.SaveChangesAsync();
            (securityTeam, contractor) = (securityRole.Id, contractorRole.Id);
            (worker, noUpdate, readOnly) = (workerPolicy.Id, noUpdatePolicy.Id, readOnlyPolicy.Id);
            member = await auth.Roles.Where(r => r.Name == ProjectTrackerBuiltInRoles.MemberName).Select(r => r.Id).SingleAsync();

            async Task<Guid> PersonAsync(string name, params Guid[] roles)
            {
                var user = new User { ExternalUserId = $"kc-{name}-{org.Suffix}", Email = $"{name.ToLower()}-{org.Suffix}@example.com", DisplayName = name, IsActive = true };
                auth.Users.Add(user);
                await auth.SaveChangesAsync();
                var inTenant = new Membership { UserId = user.Id, LevelId = tenantLevel, ScopeId = org.TenantId, Status = MembershipStatus.Active };
                auth.Memberships.Add(inTenant);
                await auth.SaveChangesAsync();
                auth.Memberships.Add(new Membership { UserId = user.Id, LevelId = projectLevel, ScopeId = projectId, ParentMembershipId = inTenant.Id, Status = MembershipStatus.Active });
                foreach (var role in roles)
                    auth.UserRoles.Add(new UserRole { UserId = user.Id, RoleId = role, LevelId = projectLevel, ScopeId = projectId, Source = RoleAssignmentSource.Manual });
                await auth.SaveChangesAsync();
                return user.Id;
            }

            dana = await PersonAsync("Dana", member);
            sam = await PersonAsync("Sam", member, securityTeam);
            carl = await PersonAsync("Carl", contractor);
        }

        var story = new Story(org, projectId, dana, sam, carl, securityTeam, contractor, readOnly, areas, keys);
        await GrantAsync(story, "Frontend", member, worker);
        await GrantAsync(story, "Backend", member, worker);
        await GrantAsync(story, "Security", securityTeam, worker);
        await GrantAsync(story, "Pen tests", securityTeam, noUpdate);
        await GrantAsync(story, "Frontend", contractor, readOnly);
        return story;
    }

    /// <summary>Ann gives a role a policy on an area, through the framework's API.</summary>
    private async Task GrantAsync(Story story, string area, Guid roleId, Guid policyId)
    {
        var response = await SendAsync(HttpMethod.Post, "/api/access-grants", story.Ann,
            new { itemType = nameof(Area), itemId = story.Areas[area], roleId, policyId });
        response.StatusCode.Should().BeOneOf([HttpStatusCode.OK, HttpStatusCode.Created], await response.Content.ReadAsStringAsync());
    }

    private string TokenOf(Story story, Guid userId) => Fixture.GenerateTestToken(userId, story.Org.TenantId);

    private async Task<string[]> TitlesAsync(Story story, string token, string url)
    {
        var response = await SendAsync(HttpMethod.Get, url, token);
        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        var page = await DataAsync(response);
        var titles = page.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("title").GetString()!).ToArray();
        page.GetProperty("totalRecords").GetInt32().Should().Be(titles.Length, "the total counts only what the reader may see");
        return titles;
    }

    private Task<string[]> ListAsync(Story story, string token)
        => TitlesAsync(story, token, $"/api/projects/{story.ProjectId}/issues?pageSize=50");

    private Task<HttpResponseMessage> UpdateAsync(Story story, string token, string area, string? newArea = null, Guid? assigneeId = null)
        => SendAsync(HttpMethod.Put, $"/api/issues/{story.Keys[area]}", token, new
        {
            title = $"{area} changed",
            areaId = (newArea ?? area) == NoArea ? (Guid?)null : story.Areas[newArea ?? area],
            assigneeId,
        });

    private async Task DeliverAsync()
    {
        var dispatcher = Fixture.Services.GetRequiredService<IOutboxDispatcher>();
        for (var i = 0; i < 50 && (await dispatcher.DeliverDueAsync()).Taken > 0; i++)
        {
        }
    }

    // ── reads ────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Lists_FollowTheGrants_ForEachPerson()
    {
        var story = await SeedAsync();

        var dana = await ListAsync(story, TokenOf(story, story.Dana));
        var sam = await ListAsync(story, TokenOf(story, story.Sam));
        var carl = await ListAsync(story, TokenOf(story, story.Carl));
        var ann = await ListAsync(story, story.Ann);

        dana.Should().BeEquivalentTo(NoArea, "Frontend", "Backend", "Payments");
        sam.Should().BeEquivalentTo(NoArea, "Frontend", "Backend", "Payments", "Security", "Vulnerabilities", "Pen tests");
        carl.Should().BeEquivalentTo(NoArea, "Frontend");
        ann.Should().BeEquivalentTo([NoArea], "an admin sees a restricted area only through a grant");
    }

    [Fact]
    public async Task AnIssueTheReaderMayNotSee_IsNotFound_WithItsHistory()
    {
        var story = await SeedAsync();
        var dana = TokenOf(story, story.Dana);

        var get = await SendAsync(HttpMethod.Get, $"/api/issues/{story.Keys["Pen tests"]}", dana);
        var history = await SendAsync(HttpMethod.Get, $"/api/issues/{story.Keys["Pen tests"]}/history", dana);
        var update = await UpdateAsync(story, dana, "Pen tests");
        var delete = await SendAsync(HttpMethod.Delete, $"/api/issues/{story.Keys["Pen tests"]}", dana);
        var payments = await SendAsync(HttpMethod.Get, $"/api/issues/{story.Keys["Payments"]}", dana);

        get.StatusCode.Should().Be(HttpStatusCode.NotFound);
        history.StatusCode.Should().Be(HttpStatusCode.NotFound);
        update.StatusCode.Should().Be(HttpStatusCode.NotFound);
        delete.StatusCode.Should().Be(HttpStatusCode.NotFound);
        payments.StatusCode.Should().Be(HttpStatusCode.OK, "Backend's grant covers Payments");
        (await DataAsync(payments)).GetProperty("areaName").GetString().Should().Be("Payments");
    }

    // ── changes ──────────────────────────────────────────────────────────────

    [Fact]
    public async Task Changes_NeedTheAreasUpdate_AndADenyBelowWins()
    {
        var story = await SeedAsync();
        var sam = TokenOf(story, story.Sam);
        var carl = TokenOf(story, story.Carl);

        var penTest = await UpdateAsync(story, sam, "Pen tests");
        var vulnerability = await UpdateAsync(story, sam, "Vulnerabilities");
        var readOnly = await UpdateAsync(story, carl, "Frontend");

        penTest.StatusCode.Should().Be(HttpStatusCode.Forbidden, "No update on Pen tests wins over Issue worker on Security");
        vulnerability.StatusCode.Should().Be(HttpStatusCode.OK, await vulnerability.Content.ReadAsStringAsync());
        readOnly.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task CreateAndMove_NeedTheTargetArea()
    {
        var story = await SeedAsync();
        var dana = TokenOf(story, story.Dana);

        var inFrontend = await SendAsync(HttpMethod.Post, $"/api/projects/{story.ProjectId}/issues", dana, new { title = "New", areaId = story.Areas["Frontend"] });
        var inSecurity = await SendAsync(HttpMethod.Post, $"/api/projects/{story.ProjectId}/issues", dana, new { title = "New", areaId = story.Areas["Security"] });
        var toSecurity = await UpdateAsync(story, dana, "Frontend", "Security");
        var tree = await DataAsync(await SendAsync(HttpMethod.Get, $"/api/projects/{story.ProjectId}/areas", dana));

        inFrontend.StatusCode.Should().Be(HttpStatusCode.Created, await inFrontend.Content.ReadAsStringAsync());
        inSecurity.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        toSecurity.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        tree.EnumerateArray().Where(a => a.GetProperty("mayAddIssues").GetBoolean()).Select(a => a.GetProperty("name").GetString())
            .Should().BeEquivalentTo("Frontend", "Backend", "Payments");
    }

    [Fact]
    public async Task AMove_HidesTheIssueFromDana_AndAGrantOnBackend_ShowsCarlPayments()
    {
        var story = await SeedAsync();

        var moved = await UpdateAsync(story, TokenOf(story, story.Sam), "Frontend", "Security");
        var dana = await ListAsync(story, TokenOf(story, story.Dana));
        await GrantAsync(story, "Backend", story.Contractor, story.ReadOnly);
        var carl = await ListAsync(story, TokenOf(story, story.Carl));

        moved.StatusCode.Should().Be(HttpStatusCode.OK, await moved.Content.ReadAsStringAsync());
        dana.Should().BeEquivalentTo(NoArea, "Backend", "Payments");
        carl.Should().BeEquivalentTo(NoArea, "Backend", "Payments");
    }

    [Fact]
    public async Task Ann_SeesSecurity_OnlyAfterJoiningSecurityTeam_AndTheAuditLogHasTheGrants()
    {
        var story = await SeedAsync();
        var before = await SendAsync(HttpMethod.Get, $"/api/issues/{story.Keys["Pen tests"]}", story.Ann);

        var joined = await SendAsync(HttpMethod.Post,
            $"/api/members/{story.Org.AdminId}/roles/{story.SecurityTeam}?level=project&scope={story.ProjectId}", story.Ann);
        var ann = await ListAsync(story, story.Ann);
        await DeliverAsync();
        var log = await DataAsync(await SendAsync(HttpMethod.Get, "/api/audit?pageSize=100&filters[recordType]=Area", story.Ann));

        before.StatusCode.Should().Be(HttpStatusCode.NotFound);
        joined.StatusCode.Should().Be(HttpStatusCode.Created, await joined.Content.ReadAsStringAsync());
        ann.Should().BeEquivalentTo(NoArea, "Security", "Vulnerabilities", "Pen tests");
        var entries = log.GetProperty("items").EnumerateArray().ToList();
        entries.Should().HaveCount(5).And.OnlyContain(e => e.GetProperty("action").GetString() == "access.granted");
        entries.Select(e => e.GetProperty("recordId").GetString()).Should().Contain(story.Areas["Pen tests"].ToString());
    }

    // ── the assignee (Q3), For You, the Audit log ────────────────────────────

    [Fact]
    public async Task AnAssigneeWhoCannotSeeTheArea_IsRefused_AndLeftOutOfThePicker()
    {
        var story = await SeedAsync();
        var sam = TokenOf(story, story.Sam);

        var carl = await UpdateAsync(story, sam, "Vulnerabilities", assigneeId: story.Carl);
        var himself = await UpdateAsync(story, sam, "Vulnerabilities", assigneeId: story.Sam);
        var dana = await UpdateAsync(story, sam, "Frontend", assigneeId: story.Dana);
        var danaMoved = await UpdateAsync(story, sam, "Frontend", "Security", story.Dana);
        var inArea = await DataAsync(await SendAsync(HttpMethod.Get, $"/api/projects/{story.ProjectId}/assignees?areaId={story.Areas["Vulnerabilities"]}", sam));
        var noArea = await DataAsync(await SendAsync(HttpMethod.Get, $"/api/projects/{story.ProjectId}/assignees", sam));

        carl.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var error = (await BodyAsync(carl)).GetProperty("fieldErrors")[0];
        error.GetProperty("field").GetString().Should().Be("assigneeId");
        error.GetProperty("message").GetString().Should().Be("Carl cannot see issues in Vulnerabilities.");
        himself.StatusCode.Should().Be(HttpStatusCode.OK, await himself.Content.ReadAsStringAsync());
        dana.StatusCode.Should().Be(HttpStatusCode.OK, await dana.Content.ReadAsStringAsync());
        danaMoved.StatusCode.Should().Be(HttpStatusCode.BadRequest, "the assignee would lose sight of it");
        inArea.EnumerateArray().Select(p => p.GetProperty("userId").GetGuid()).Should().BeEquivalentTo([story.Sam]);
        noArea.EnumerateArray().Select(p => p.GetProperty("userId").GetGuid())
            .Should().BeEquivalentTo([story.Org.AdminId, story.Dana, story.Sam, story.Carl]);
    }

    [Fact]
    public async Task ForYou_AndTheAuditLog_LeaveOutWhatTheReaderCannotSee()
    {
        var story = await SeedAsync();
        var sam = TokenOf(story, story.Sam);
        (await UpdateAsync(story, sam, "Vulnerabilities", assigneeId: story.Sam)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await UpdateAsync(story, sam, NoArea, assigneeId: story.Sam)).StatusCode.Should().Be(HttpStatusCode.OK);
        var samsIssues = $"/api/issues?pageSize=50&multiValueFilters[assigneeId]={story.Sam}";

        var forDana = await TitlesAsync(story, TokenOf(story, story.Dana), samsIssues);
        var forSam = await TitlesAsync(story, sam, samsIssues);
        await DeliverAsync();
        var log = await DataAsync(await SendAsync(HttpMethod.Get, "/api/audit?pageSize=100&filters[recordType]=Issue", story.Ann));

        forDana.Should().BeEquivalentTo([$"{NoArea} changed"]);
        forSam.Should().BeEquivalentTo($"{NoArea} changed", "Vulnerabilities changed");
        log.GetProperty("items").EnumerateArray().Select(e => e.GetProperty("recordLabel").GetString())
            .Should().Equal([story.Keys[NoArea]], "Ann may not read the Vulnerabilities issue, so its entry is hidden");
    }
}
