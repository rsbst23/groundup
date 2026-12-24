using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using FluentAssertions;
using ProjectTracker.Api.Permissions;
using ProjectTracker.Tests.Integration.Fixtures;

namespace ProjectTracker.Tests.Integration.Http;

/// <summary>
/// GU-92D: <c>GET /api/issues</c>, the organization's issues assigned to the named people, from every project
/// the caller may read. Newest update first, the project's name on each row, sorting and filtering by it, the
/// search across projects, the projects the caller may not read left out of the rows and the total, and the
/// 400 without an assignee.
/// </summary>
[Collection("Auth")]
public sealed class IssueAcrossApiTests : OrganizationApiTestBase
{
    public IssueAcrossApiTests(ProjectTrackerAuthFactory fixture) : base(fixture)
    {
    }

    // ── helpers ──────────────────────────────────────────────────────────────

    /// <summary>A project named <c>{name} {suffix}</c>; Private unless <paramref name="accessLevel"/> says otherwise.</summary>
    private async Task<Guid> CreateProjectAsync(Organization org, string name, string key, int accessLevel = 0)
    {
        var response = await SendAsync(HttpMethod.Post, "/api/projects", org.AdminToken, new { name = $"{name} {org.Suffix}", key, accessLevel });
        response.StatusCode.Should().Be(HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        return (await DataAsync(response)).GetProperty("id").GetGuid();
    }

    private async Task CreateIssueAsync(Organization org, Guid projectId, string title, Guid? assigneeId = null)
    {
        var response = await SendAsync(HttpMethod.Post, $"/api/projects/{projectId}/issues", org.AdminToken, new { title, assigneeId });
        response.StatusCode.Should().Be(HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
    }

    private async Task PutAsync(Organization org, string key, object body)
    {
        var response = await SendAsync(HttpMethod.Put, $"/api/issues/{key}", org.AdminToken, body);
        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
    }

    private async Task<(JsonElement Data, HttpResponseMessage Response)> AcrossAsync(string token, string query)
    {
        var response = await SendAsync(HttpMethod.Get, $"/api/issues?{query}", token);
        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return (await DataAsync(response), response);
    }

    private static List<string> Keys(JsonElement data)
        => data.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("key").GetString()!).ToList();

    /// <summary>
    /// Two Private projects of the admin's, Alpha (<c>ALP</c>) and Beta (<c>BET</c>): ALP-1 and BET-1 assigned to
    /// the admin, ALP-2 and BET-2 unassigned, created in that order.
    /// </summary>
    private async Task<Organization> SeedTwoProjectsAsync()
    {
        var org = await SeedOrganizationAsync();
        var alpha = await CreateProjectAsync(org, "Alpha", "ALP");
        var beta = await CreateProjectAsync(org, "Beta", "BET");
        await CreateIssueAsync(org, alpha, "Alpha one", org.AdminId);
        await CreateIssueAsync(org, beta, "Beta one", org.AdminId);
        await CreateIssueAsync(org, alpha, "Alpha two");
        await CreateIssueAsync(org, beta, "Beta two");
        return org;
    }

    private static string Admin(Organization org) => $"multiValueFilters[assigneeId]={org.AdminId}";

    // ── the rows ─────────────────────────────────────────────────────────────

    [Fact]
    public async Task Across_ThePersonsIssuesOfEveryProject_NewestUpdateFirst_WithTheProjectName()
    {
        var org = await SeedTwoProjectsAsync();

        var (before, _) = await AcrossAsync(org.AdminToken, Admin(org));
        await PutAsync(org, "ALP-1", new { title = "Alpha one, changed", assigneeId = org.AdminId });
        var (after, _) = await AcrossAsync(org.AdminToken, Admin(org));

        Keys(before).Should().Equal(new[] { "BET-1", "ALP-1" }, "never updated, the newest created comes first");
        Keys(after).Should().Equal(new[] { "ALP-1", "BET-1" }, "the update makes ALP-1 the newest");
        after.GetProperty("items")[0].GetProperty("projectName").GetString().Should().Be($"Alpha {org.Suffix}");
        after.GetProperty("items")[1].GetProperty("projectName").GetString().Should().Be($"Beta {org.Suffix}");
    }

    [Fact]
    public async Task Across_TheIdInFilters_WorksAsInMultiValueFilters()
    {
        var org = await SeedTwoProjectsAsync();

        var (data, _) = await AcrossAsync(org.AdminToken, $"sortBy=key&filters[assigneeId]={org.AdminId}");

        Keys(data).Should().BeEquivalentTo("ALP-1", "BET-1");
    }

    [Fact]
    public async Task Across_Unassigned_AddsOnlyTheUnassignedIssuesOfTheProjectsHoldingThePersonsIssues()
    {
        var org = await SeedTwoProjectsAsync();
        var gamma = await CreateProjectAsync(org, "Gamma", "GAM");
        await CreateIssueAsync(org, gamma, "Gamma one");

        var (data, _) = await AcrossAsync(org.AdminToken, $"pageSize=100&{Admin(org)}&multiValueFilters[assigneeId]=");

        Keys(data).Should().BeEquivalentTo(new[] { "ALP-1", "ALP-2", "BET-1", "BET-2" }, "GAM holds none of the admin's issues");
    }

    [Fact]
    public async Task Across_AReassignedIssue_Leaves()
    {
        var org = await SeedTwoProjectsAsync();

        await PutAsync(org, "BET-1", new { title = "Beta one" });
        var (data, _) = await AcrossAsync(org.AdminToken, Admin(org));

        Keys(data).Should().Equal("ALP-1");
    }

    // ── what the caller may read ─────────────────────────────────────────────

    [Fact]
    public async Task Across_AProjectTheCallerMayNotRead_IsLeftOut_OfTheRowsAndTheTotal()
    {
        // Anyone's issues may be asked for (D3); the member reads Alpha as a Viewer and is not in Beta
        var org = await SeedTwoProjectsAsync();
        var alpha = await ProjectIdAsync(org, "ALP-1");
        await GiveMemberRoleAsync(org, alpha, ProjectTrackerBuiltInRoles.ViewerName);

        var (data, response) = await AcrossAsync(org.MemberToken, Admin(org));

        Keys(data).Should().Equal("ALP-1");
        data.GetProperty("totalRecords").GetInt32().Should().Be(1);
        response.Headers.GetValues("X-Total-Count").Single().Should().Be("1");
    }

    [Fact]
    public async Task Across_RemovedFromTheProject_TheIssuesLeaveOnTheNextRequest_AndStayAssigned()
    {
        var org = await SeedOrganizationAsync();
        var alpha = await CreateProjectAsync(org, "Alpha", "ALP");
        await GiveMemberRoleAsync(org, alpha, ProjectTrackerBuiltInRoles.MemberName);
        await CreateIssueAsync(org, alpha, "For the member", org.MemberId);
        var mine = $"multiValueFilters[assigneeId]={org.MemberId}";
        var (before, _) = await AcrossAsync(org.MemberToken, mine);

        var removed = await SendInProjectAsync(HttpMethod.Delete, $"/api/members/{org.MemberId}", org.AdminToken, alpha);
        var (after, _) = await AcrossAsync(org.MemberToken, mine);
        var issue = await SendAsync(HttpMethod.Get, "/api/issues/ALP-1", org.AdminToken);

        Keys(before).Should().Equal("ALP-1");
        removed.StatusCode.Should().Be(HttpStatusCode.OK, await removed.Content.ReadAsStringAsync());
        Keys(after).Should().BeEmpty();
        (await DataAsync(issue)).GetProperty("assigneeId").GetGuid().Should().Be(org.MemberId, "removing the member does not unassign");
    }

    [Fact]
    public async Task Across_AProjectMadePrivate_ItsIssuesLeaveOnTheNextRequest()
    {
        // Limited: the organization's members read it without being members
        var org = await SeedOrganizationAsync();
        var limited = await CreateProjectAsync(org, "Limited", "LIM", accessLevel: 1);
        await CreateIssueAsync(org, limited, "The admin's", org.AdminId);
        var (before, _) = await AcrossAsync(org.MemberToken, Admin(org));

        var closed = await SendAsync(HttpMethod.Put, $"/api/projects/{limited}", org.AdminToken,
            new { id = limited, name = $"Limited {org.Suffix}", accessLevel = 0 });
        var (after, _) = await AcrossAsync(org.MemberToken, Admin(org));

        Keys(before).Should().Equal("LIM-1");
        closed.StatusCode.Should().Be(HttpStatusCode.OK, await closed.Content.ReadAsStringAsync());
        Keys(after).Should().BeEmpty();
    }

    [Fact]
    public async Task Across_AnotherOrganizationsIssues_NeverShow()
    {
        var org = await SeedTwoProjectsAsync();
        var other = await SeedOrganizationAsync();

        var (data, _) = await AcrossAsync(other.AdminToken, Admin(org));

        Keys(data).Should().BeEmpty();
        data.GetProperty("totalRecords").GetInt32().Should().Be(0);
    }

    // ── sorting, filtering, searching, paging ────────────────────────────────

    [Fact]
    public async Task Across_SortedAndFilteredByTheProjectName()
    {
        var org = await SeedTwoProjectsAsync();

        var (ascending, _) = await AcrossAsync(org.AdminToken, $"sortBy=projectName&{Admin(org)}");
        var (descending, _) = await AcrossAsync(org.AdminToken, $"sortBy=projectName%20desc&{Admin(org)}");
        var (beta, _) = await AcrossAsync(org.AdminToken, $"containsFilters[projectName]=BETA&{Admin(org)}");

        Keys(ascending).Should().Equal("ALP-1", "BET-1");
        Keys(descending).Should().Equal("BET-1", "ALP-1");
        Keys(beta).Should().Equal("BET-1");
    }

    [Theory]
    [InlineData("BET-1", new[] { "BET-1" })]
    [InlineData("bet-1", new[] { "BET-1" })]
    [InlineData("1", new[] { "ALP-1", "BET-1" })]
    [InlineData("beta", new[] { "BET-1" })]
    public async Task Across_SearchedByKeyNumberOrTitle(string term, string[] expected)
    {
        var org = await SeedTwoProjectsAsync();

        var (data, _) = await AcrossAsync(org.AdminToken, $"sortBy=key&searchTerm={term}&{Admin(org)}");

        Keys(data).Should().BeEquivalentTo(expected);
    }

    [Fact]
    public async Task Across_Paged_WithThePaginationHeaders()
    {
        var org = await SeedTwoProjectsAsync();

        var (data, response) = await AcrossAsync(org.AdminToken, $"pageNumber=2&pageSize=1&{Admin(org)}");

        Keys(data).Should().Equal("ALP-1");
        response.Headers.GetValues("X-Total-Count").Single().Should().Be("2");
        response.Headers.GetValues("X-Page-Number").Single().Should().Be("2");
        response.Headers.GetValues("X-Page-Size").Single().Should().Be("1");
        response.Headers.GetValues("X-Total-Pages").Single().Should().Be("2");
    }

    // ── refusals ─────────────────────────────────────────────────────────────

    // GU-169: no assignee, a search text (quick search)

    [Theory]
    [InlineData("BET-2", new[] { "BET-2" })]
    [InlineData("bet-2", new[] { "BET-2" })]
    [InlineData("2", new[] { "ALP-2", "BET-2" })]
    [InlineData("two", new[] { "ALP-2", "BET-2" })]
    [InlineData("ALPHA", new[] { "ALP-1", "ALP-2" })]
    [InlineData("nothing like this", new string[0])]
    public async Task AcrossAll_NoAssignee_SearchesEveryProjectByKeyNumberOrTitle(string term, string[] expected)
    {
        var org = await SeedTwoProjectsAsync();

        var (data, _) = await AcrossAsync(org.AdminToken, $"sortBy=key&searchTerm={Uri.EscapeDataString(term)}");

        Keys(data).Should().BeEquivalentTo(expected, "unassigned issues are found too");
        data.GetProperty("totalRecords").GetInt32().Should().Be(expected.Length);
    }

    [Fact]
    public async Task AcrossAll_NoAssignee_NewestUpdateFirst_AndPaged()
    {
        var org = await SeedTwoProjectsAsync();

        var (first, response) = await AcrossAsync(org.AdminToken, "searchTerm=one&pageNumber=1&pageSize=1");
        await PutAsync(org, "ALP-1", new { title = "Alpha one, changed", assigneeId = org.AdminId });
        var (updated, _) = await AcrossAsync(org.AdminToken, "searchTerm=one");

        Keys(first).Should().Equal(new[] { "BET-1" }, "never updated, the newest created comes first");
        response.Headers.GetValues("X-Total-Count").Single().Should().Be("2");
        Keys(updated).Should().Equal("ALP-1", "BET-1");
    }

    [Fact]
    public async Task AcrossAll_NoAssignee_AProjectTheCallerMayNotRead_IsLeftOut_OfTheRowsAndTheTotal()
    {
        var org = await SeedTwoProjectsAsync();
        var alpha = await ProjectIdAsync(org, "ALP-1");
        await GiveMemberRoleAsync(org, alpha, ProjectTrackerBuiltInRoles.ViewerName);

        var (data, response) = await AcrossAsync(org.MemberToken, "sortBy=key&searchTerm=one");
        var (byKey, _) = await AcrossAsync(org.MemberToken, "searchTerm=BET-1");

        Keys(data).Should().Equal("ALP-1");
        data.GetProperty("totalRecords").GetInt32().Should().Be(1);
        response.Headers.GetValues("X-Total-Count").Single().Should().Be("1");
        Keys(byKey).Should().BeEmpty("the member may not read BET");
    }

    [Fact]
    public async Task AcrossAll_NoAssignee_AnotherOrganizationsIssues_NeverShow()
    {
        var org = await SeedTwoProjectsAsync();
        var other = await SeedOrganizationAsync();
        await CreateIssueAsync(other, await CreateProjectAsync(other, "Other", "OTH"), "Alpha elsewhere");

        var (data, _) = await AcrossAsync(other.AdminToken, "searchTerm=alpha");
        var (mine, _) = await AcrossAsync(org.AdminToken, "searchTerm=elsewhere");

        Keys(data).Should().Equal("OTH-1");
        Keys(mine).Should().BeEmpty();
    }

    [Fact]
    public async Task AcrossAll_WithAnAssigneeAndText_StaysWithThePersonsIssues()
    {
        var org = await SeedTwoProjectsAsync();

        var (data, _) = await AcrossAsync(org.AdminToken, $"sortBy=key&searchTerm=one&{Admin(org)}");
        var (none, _) = await AcrossAsync(org.AdminToken, $"searchTerm=two&{Admin(org)}");

        Keys(data).Should().Equal("ALP-1", "BET-1");
        Keys(none).Should().BeEmpty("ALP-2 and BET-2 are unassigned");
    }

    // refusals: no valid assignee and no text to search with

    public static TheoryData<string> RefusedQueries => new()
    {
        "",
        "multiValueFilters[assigneeId]=",
        "filters[assigneeId]=me",
        "searchTerm=%20%20",
        "searchTerm=checkout&multiValueFilters[assigneeId]=",
        "searchTerm=checkout&filters[assigneeId]=me",
        string.Join("&", Enumerable.Range(0, 21).Select(_ => $"multiValueFilters[assigneeId]={Guid.NewGuid()}"))
    };

    [Theory]
    [MemberData(nameof(RefusedQueries))]
    public async Task Across_WithoutAValidAssignee_Is400AssigneeRequired(string query)
    {
        var org = await SeedOrganizationAsync();

        var response = await SendAsync(HttpMethod.Get, $"/api/issues?{query}", org.AdminToken);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest, await response.Content.ReadAsStringAsync());
        (await ErrorCodeAsync(response)).Should().Be("ASSIGNEE_REQUIRED");
        (await BodyAsync(response)).GetProperty("fieldErrors").EnumerateArray()
            .Select(f => f.GetProperty("field").GetString()).Should().Equal("assigneeId");
    }

    private async Task<Guid> ProjectIdAsync(Organization org, string key)
        => (await DataAsync(await SendAsync(HttpMethod.Get, $"/api/issues/{key}", org.AdminToken))).GetProperty("projectId").GetGuid();

    private Task<HttpResponseMessage> SendInProjectAsync(HttpMethod method, string url, string token, Guid projectId)
    {
        var request = new HttpRequestMessage(method, url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        request.Headers.Add("X-GroundUp-Scope", $"project:{projectId}");
        return Client.SendAsync(request);
    }
}
