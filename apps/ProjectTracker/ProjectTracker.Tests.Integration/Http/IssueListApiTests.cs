using System.Net;
using System.Text.Json;
using FluentAssertions;
using ProjectTracker.Tests.Integration.Fixtures;

namespace ProjectTracker.Tests.Integration.Http;

/// <summary>
/// GU-92 (R3.1, R3.7): a project's issue list over HTTP. The framework's list pipeline with the issue's field
/// map: filters with one or several values, sort by key as numbers, search by key or title, paging, the 100
/// cap and the pagination headers. These replace the checks the retired sample data carried.
/// </summary>
[Collection("Auth")]
public sealed class IssueListApiTests : OrganizationApiTestBase
{
    public IssueListApiTests(ProjectTrackerAuthFactory fixture) : base(fixture)
    {
    }

    /// <summary>
    /// An organization with a project <c>LST</c> and twelve issues: numbers 1 to 12, titled <c>Issue n</c>, with
    /// type n % 4, status n % 3, priority n % 5, and 3, 6, 9 and 12 flagged.
    /// </summary>
    private async Task<(Organization Org, Guid ProjectId)> SeedAsync()
    {
        var org = await SeedOrganizationAsync();
        var project = await SendAsync(HttpMethod.Post, "/api/projects", org.AdminToken, new { name = $"List {org.Suffix}", key = "LST" });
        project.StatusCode.Should().Be(HttpStatusCode.Created, await project.Content.ReadAsStringAsync());
        var projectId = (await DataAsync(project)).GetProperty("id").GetGuid();
        for (var n = 1; n <= 12; n++)
        {
            var created = await SendAsync(HttpMethod.Post, $"/api/projects/{projectId}/issues", org.AdminToken,
                new { title = $"Issue {n}", type = n % 4, status = n % 3, priority = n % 5, isFlagged = n % 3 == 0 });
            created.StatusCode.Should().Be(HttpStatusCode.Created, await created.Content.ReadAsStringAsync());
        }

        return (org, projectId);
    }

    private async Task<(JsonElement Data, HttpResponseMessage Response)> ListAsync(Organization org, Guid projectId, string query)
    {
        var response = await SendAsync(HttpMethod.Get, $"/api/projects/{projectId}/issues?{query}", org.AdminToken);
        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return (await DataAsync(response), response);
    }

    private static List<int> Numbers(JsonElement data)
        => data.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("number").GetInt32()).ToList();

    [Fact]
    public async Task List_ByDefault_NewestFirst()
    {
        var (org, projectId) = await SeedAsync();

        var (data, _) = await ListAsync(org, projectId, "pageSize=100");

        Numbers(data).Should().Equal(Enumerable.Range(1, 12).Reverse());
    }

    [Fact]
    public async Task List_SortedByKey_SortsByNumber_NotAsText()
    {
        var (org, projectId) = await SeedAsync();

        var (ascending, _) = await ListAsync(org, projectId, "sortBy=key");
        var (descending, _) = await ListAsync(org, projectId, "sortBy=key%20desc");

        Numbers(ascending).Should().Equal(Enumerable.Range(1, 10), "issue 10 comes after 9, not after 1 (default page of 10)");
        Numbers(descending).Take(3).Should().Equal(12, 11, 10);
    }

    [Fact]
    public async Task List_SortedByPriority_ThenByKey()
    {
        var (org, projectId) = await SeedAsync();

        var (data, _) = await ListAsync(org, projectId, "sortBy=priority,key&pageSize=3");

        Numbers(data).Should().Equal(new[] { 5, 10, 1 }, "priority 0 (Highest) is 5 and 10, then priority 1 starts with 1");
    }

    [Fact]
    public async Task List_FilteredByOneStatus_AndBySeveral()
    {
        var (org, projectId) = await SeedAsync();

        var (done, _) = await ListAsync(org, projectId, "sortBy=key&filters[status]=2");
        var (open, _) = await ListAsync(org, projectId, "sortBy=key&pageSize=100&multiValueFilters[status]=0&multiValueFilters[status]=1");

        Numbers(done).Should().Equal(2, 5, 8, 11);
        Numbers(open).Should().Equal(1, 3, 4, 6, 7, 9, 10, 12);
    }

    [Fact]
    public async Task List_FilteredByFlag_AndByAssignee()
    {
        var (org, projectId) = await SeedAsync();
        var assigned = await SendAsync(HttpMethod.Put, "/api/issues/LST-4", org.AdminToken, new { title = "Issue 4", assigneeId = org.AdminId });
        assigned.StatusCode.Should().Be(HttpStatusCode.OK, await assigned.Content.ReadAsStringAsync());

        var (flagged, _) = await ListAsync(org, projectId, "sortBy=key&filters[isFlagged]=true");
        var (mine, _) = await ListAsync(org, projectId, $"filters[assigneeId]={org.AdminId}");

        Numbers(flagged).Should().Equal(3, 6, 9, 12);
        Numbers(mine).Should().Equal(4);
        mine.GetProperty("items")[0].GetProperty("assigneeName").GetString().Should().Be("Admin");
    }

    [Fact]
    public async Task List_Unassigned_AndUnassignedOrAPerson()
    {
        // GU-92B: an empty value means no value, so Unassigned is an empty assigneeId
        var (org, projectId) = await SeedAsync();
        await PutAsync(org, "LST-4", new { title = "Issue 4", assigneeId = org.AdminId });

        var (unassigned, _) = await ListAsync(org, projectId, "sortBy=key&pageSize=100&multiValueFilters[assigneeId]=");
        var (unassignedOrAdmin, _) = await ListAsync(org, projectId,
            $"sortBy=key&pageSize=100&multiValueFilters[assigneeId]=&multiValueFilters[assigneeId]={org.AdminId}");
        var (unassignedOrSomeoneElse, _) = await ListAsync(org, projectId,
            $"sortBy=key&pageSize=100&multiValueFilters[assigneeId]=&multiValueFilters[assigneeId]={Guid.NewGuid()}");

        Numbers(unassigned).Should().Equal(1, 2, 3, 5, 6, 7, 8, 9, 10, 11, 12);
        Numbers(unassignedOrAdmin).Should().Equal(Enumerable.Range(1, 12));
        Numbers(unassignedOrSomeoneElse).Should().Equal(1, 2, 3, 5, 6, 7, 8, 9, 10, 11, 12);
    }

    [Fact]
    public async Task List_TitleContains()
    {
        var (org, projectId) = await SeedAsync();
        var (data, _) = await ListAsync(org, projectId, "sortBy=key&containsFilters[title]=SUE%201");
        Numbers(data).Should().Equal(1, 10, 11, 12);
    }

    [Fact]
    public async Task List_DueRange_IsInclusive()
    {
        var (org, projectId) = await SeedAsync();
        await PutAsync(org, "LST-2", new { title = "Issue 2", dueDate = "2027-01-01" });
        await PutAsync(org, "LST-3", new { title = "Issue 3", dueDate = "2027-01-31" });
        await PutAsync(org, "LST-5", new { title = "Issue 5", dueDate = "2027-02-01" });

        var (data, _) = await ListAsync(org, projectId, "sortBy=key&minFilters[dueDate]=2027-01-01&maxFilters[dueDate]=2027-01-31");

        Numbers(data).Should().Equal(2, 3);
    }

    [Fact]
    public async Task List_UpdatedRange_TakesUtcInstants()
    {
        // GU-92B (D6): the web app sends a local day as UTC instants; they must stay UTC for timestamptz
        var (org, projectId) = await SeedAsync();
        await PutAsync(org, "LST-6", new { title = "Issue 6" });
        var now = DateTime.UtcNow;
        string Utc(DateTime t) => Uri.EscapeDataString(t.ToString("yyyy-MM-ddTHH:mm:ss.fffZ", System.Globalization.CultureInfo.InvariantCulture));

        var (around, _) = await ListAsync(org, projectId,
            $"pageSize=100&minFilters[updatedAt]={Utc(now.AddMinutes(-5))}&maxFilters[updatedAt]={Utc(now.AddMinutes(5))}");
        var (before, _) = await ListAsync(org, projectId, $"pageSize=100&maxFilters[updatedAt]={Utc(now.AddMinutes(-5))}");

        Numbers(around).Should().Equal(6);
        Numbers(before).Should().BeEmpty();
    }

    private async Task PutAsync(Organization org, string key, object body)
    {
        var response = await SendAsync(HttpMethod.Put, $"/api/issues/{key}", org.AdminToken, body);
        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
    }

    [Theory]
    [InlineData("LST-7")]
    [InlineData("lst-7")]
    [InlineData("7")]
    public async Task List_SearchedByKeyOrNumber_FindsThatIssue(string term)
    {
        var (org, projectId) = await SeedAsync();

        var (data, _) = await ListAsync(org, projectId, $"searchTerm={term}");

        Numbers(data).Should().Equal(7);
    }

    [Fact]
    public async Task List_SearchedByText_MatchesTheTitle()
    {
        var (org, projectId) = await SeedAsync();

        var (data, _) = await ListAsync(org, projectId, "sortBy=key&searchTerm=issue%201");

        Numbers(data).Should().Equal(1, 10, 11, 12);
    }

    [Fact]
    public async Task List_Paged_WithTheTotal_AndThePaginationHeaders()
    {
        var (org, projectId) = await SeedAsync();

        var (data, response) = await ListAsync(org, projectId, "sortBy=key&pageNumber=3&pageSize=5");

        Numbers(data).Should().Equal(11, 12);
        data.GetProperty("totalRecords").GetInt32().Should().Be(12);
        response.Headers.GetValues("X-Total-Count").Single().Should().Be("12");
        response.Headers.GetValues("X-Page-Number").Single().Should().Be("3");
        response.Headers.GetValues("X-Page-Size").Single().Should().Be("5");
        response.Headers.GetValues("X-Total-Pages").Single().Should().Be("3");
    }

    [Fact]
    public async Task List_APageSizeAbove100_IsCappedAt100()
    {
        var (org, projectId) = await SeedAsync();

        var (data, _) = await ListAsync(org, projectId, "pageSize=500");

        data.GetProperty("pageSize").GetInt32().Should().Be(100);
        Numbers(data).Should().HaveCount(12);
    }
}
