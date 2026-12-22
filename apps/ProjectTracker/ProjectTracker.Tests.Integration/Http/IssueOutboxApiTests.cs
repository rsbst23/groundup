using System.Net;
using System.Text.Json;
using FluentAssertions;
using GroundUp.Data.Postgres.Outbox;
using Microsoft.EntityFrameworkCore;
using ProjectTracker.Tests.Integration.Fixtures;

namespace ProjectTracker.Tests.Integration.Http;

/// <summary>
/// GU-125: Project Tracker on the outbox. Each issue change writes one event to <c>ProjectTrackerOutboxEvents</c> with the
/// issue's key as its label, an update carries its changed fields with old and new values, and an issue is never saved
/// without its event.
/// </summary>
[Collection("Auth")]
public sealed class IssueOutboxApiTests : OrganizationApiTestBase
{
    public IssueOutboxApiTests(ProjectTrackerAuthFactory fixture) : base(fixture)
    {
    }

    private async Task<(Organization Org, Guid ProjectId)> SeedAsync(string key)
    {
        var org = await SeedOrganizationAsync();
        var response = await SendAsync(HttpMethod.Post, "/api/projects", org.AdminToken, new { name = $"Outbox {org.Suffix}", key });
        response.StatusCode.Should().Be(HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        return (org, (await DataAsync(response)).GetProperty("id").GetGuid());
    }

    private async Task<List<OutboxEvent>> EventsOfAsync(Guid issueId)
    {
        await using var context = Fixture.CreateAppDbContext();
        return await context.Set<OutboxEvent>().AsNoTracking()
            .Where(e => e.RecordType == "Issue" && e.RecordId == issueId.ToString())
            .OrderBy(e => e.OccurredAt)
            .ToListAsync();
    }

    [Fact]
    public async Task CreateUpdateDelete_EachWriteOneEvent_LabelledWithTheKey_InTheOrganization()
    {
        var (org, projectId) = await SeedAsync("OBX");
        var created = await SendAsync(HttpMethod.Post, $"/api/projects/{projectId}/issues", org.AdminToken, new { title = "Stored", priority = 1 });
        var id = (await DataAsync(created)).GetProperty("id").GetGuid();

        await SendAsync(HttpMethod.Put, "/api/issues/OBX-1", org.AdminToken, new { title = "Stored", priority = 4 });
        await SendAsync(HttpMethod.Delete, "/api/issues/OBX-1", org.AdminToken);

        var events = await EventsOfAsync(id);
        events.Select(e => e.Type).Should().Equal(
            "GroundUp.Events.EntityCreatedEvent<ProjectTracker.Api.Dtos.IssueDto>",
            "GroundUp.Events.EntityUpdatedEvent<ProjectTracker.Api.Dtos.IssueDto>",
            "GroundUp.Events.EntityDeletedEvent<ProjectTracker.Api.Dtos.IssueDto>");
        events.Should().OnlyContain(e => e.RecordLabel == "OBX-1" && e.TenantId == org.TenantId && e.UserId == org.AdminId);
        events.Should().OnlyContain(e => e.CorrelationId != null);
    }

    [Fact]
    public async Task Update_TheEventCarriesTheChangedFields_WithOldAndNewValues()
    {
        var (org, projectId) = await SeedAsync("CHG");
        var created = await SendAsync(HttpMethod.Post, $"/api/projects/{projectId}/issues", org.AdminToken, new { title = "Before", priority = 1 });
        var id = (await DataAsync(created)).GetProperty("id").GetGuid();

        var updated = await SendAsync(HttpMethod.Put, "/api/issues/CHG-1", org.AdminToken, new { title = "After", priority = 4 });

        updated.StatusCode.Should().Be(HttpStatusCode.OK, await updated.Content.ReadAsStringAsync());
        var update = (await EventsOfAsync(id)).Single(e => e.Type.Contains("EntityUpdatedEvent"));
        using var content = JsonDocument.Parse(update.Content);
        var changes = content.RootElement.GetProperty("changes").EnumerateArray()
            .ToDictionary(c => c.GetProperty("field").GetString()!, c => (Old: c.GetProperty("oldValue").ToString(), New: c.GetProperty("newValue").ToString()));
        changes.Keys.Should().BeEquivalentTo("title", "priority");
        changes["title"].Should().Be(("Before", "After"));
        changes["priority"].Should().Be(("1", "4"));
    }

    [Fact]
    public async Task Create_WhenItsEventCannotBeStored_SavesNoIssue_AndFails()
    {
        var (org, projectId) = await SeedAsync("ATM");
        await using var context = Fixture.CreateAppDbContext();
        // The outbox is unreachable for this one request: the issue must not be saved without its event
        await context.Database.ExecuteSqlRawAsync("""ALTER TABLE "ProjectTrackerOutboxEvents" RENAME TO "ProjectTrackerOutboxEventsAway" """);
        HttpResponseMessage response;
        try
        {
            response = await SendAsync(HttpMethod.Post, $"/api/projects/{projectId}/issues", org.AdminToken, new { title = "Not without its event" });
        }
        finally
        {
            await context.Database.ExecuteSqlRawAsync("""ALTER TABLE "ProjectTrackerOutboxEventsAway" RENAME TO "ProjectTrackerOutboxEvents" """);
        }

        response.StatusCode.Should().Be(HttpStatusCode.InternalServerError);
        (await context.Issues.IgnoreQueryFilters().CountAsync(i => i.ProjectId == projectId)).Should().Be(0);
        var next = await SendAsync(HttpMethod.Post, $"/api/projects/{projectId}/issues", org.AdminToken, new { title = "With its event" });
        (await DataAsync(next)).GetProperty("key").GetString().Should().Be("ATM-1", "the number of the rolled-back issue is not used");
    }
}
