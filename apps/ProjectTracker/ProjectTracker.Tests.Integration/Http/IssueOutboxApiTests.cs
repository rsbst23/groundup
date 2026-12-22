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

    // ── the events API ───────────────────────────────────────────────────────

    private static List<string?> Labels(JsonElement page)
        => page.GetProperty("items").EnumerateArray().Select(e => e.GetProperty("recordLabel").GetString()).ToList();

    [Fact]
    public async Task EventsApi_AnOrganizationsAdmin_SeesItsEventsOnly_AMemberNone()
    {
        var (org, projectId) = await SeedAsync("EVA");
        var (other, otherProject) = await SeedAsync("EVB");
        // A session token carries the name (the test tokens leave it out unless asked)
        var named = Fixture.GenerateTestToken(org.AdminId, org.TenantId, additionalClaims: [new System.Security.Claims.Claim("name", "Admin")]);
        await SendAsync(HttpMethod.Post, $"/api/projects/{projectId}/issues", named, new { title = "Mine" });
        await SendAsync(HttpMethod.Post, $"/api/projects/{otherProject}/issues", other.AdminToken, new { title = "Theirs" });

        var admin = await SendAsync(HttpMethod.Get, "/api/events?pageSize=100&filters[recordType]=Issue", org.AdminToken);
        var member = await SendAsync(HttpMethod.Get, "/api/events", org.MemberToken);

        admin.StatusCode.Should().Be(HttpStatusCode.OK, await admin.Content.ReadAsStringAsync());
        Labels(await DataAsync(admin)).Should().Equal("EVA-1");
        admin.Headers.GetValues("X-Total-Count").Single().Should().Be("1");
        (await DataAsync(admin)).GetProperty("items")[0].GetProperty("userName").GetString().Should().Be("Admin", "GU-39: the name at the change");
        (await DataAsync(member)).GetProperty("items").GetArrayLength().Should().Be(0, "a member without events.read sees none");
    }

    [Fact]
    public async Task EventsApi_OneEvent_HasItsContent_AndAnotherOrganizationsIsNotFound()
    {
        var (org, projectId) = await SeedAsync("EVC");
        var (other, _) = await SeedAsync("EVD");
        await SendAsync(HttpMethod.Post, $"/api/projects/{projectId}/issues", org.AdminToken, new { title = "Shown" });
        var list = await DataAsync(await SendAsync(HttpMethod.Get, "/api/events?filters[recordType]=Issue", org.AdminToken));
        var id = list.GetProperty("items")[0].GetProperty("id").GetGuid();

        var mine = await SendAsync(HttpMethod.Get, $"/api/events/{id}", org.AdminToken);
        var theirs = await SendAsync(HttpMethod.Get, $"/api/events/{id}", other.AdminToken);

        mine.StatusCode.Should().Be(HttpStatusCode.OK, await mine.Content.ReadAsStringAsync());
        (await DataAsync(mine)).GetProperty("content").GetProperty("entity").GetProperty("title").GetString().Should().Be("Shown");
        theirs.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task EventsApi_RetryingAFailedDelivery_ByTheAdmin_PutsItBackInTheQueue_AMemberIsRefused()
    {
        var (org, projectId) = await SeedAsync("EVR");
        await SendAsync(HttpMethod.Post, $"/api/projects/{projectId}/issues", org.AdminToken, new { title = "Failed" });
        await using var context = Fixture.CreateAppDbContext();
        var stored = await context.Set<OutboxEvent>().SingleAsync(e => e.TenantId == org.TenantId && e.RecordLabel == "EVR-1");
        // A delivery that failed every attempt (Project Tracker has no durable listener yet: GU-125 task 5)
        var delivery = new OutboxDelivery { Id = Guid.NewGuid(), EventId = stored.Id, Listener = "Gone.Listener", Status = GroundUp.Events.Outbox.OutboxDeliveryStatus.Failed, Attempts = 10, NextAttemptAt = DateTime.UtcNow, LastError = "boom" };
        context.Set<OutboxDelivery>().Add(delivery);
        stored.Status = GroundUp.Events.Outbox.OutboxEventStatus.Failed;
        await context.SaveChangesAsync();

        var refused = await SendAsync(HttpMethod.Post, $"/api/events/{stored.Id}/deliveries/{delivery.Id}/retry", org.MemberToken);
        var retried = await SendAsync(HttpMethod.Post, $"/api/events/{stored.Id}/deliveries/{delivery.Id}/retry", org.AdminToken);
        var again = await SendAsync(HttpMethod.Post, $"/api/events/{stored.Id}/deliveries/{delivery.Id}/retry", org.AdminToken);

        refused.StatusCode.Should().Be(HttpStatusCode.NotFound, "a member cannot read the event");
        retried.StatusCode.Should().Be(HttpStatusCode.OK, await retried.Content.ReadAsStringAsync());
        var detail = await DataAsync(retried);
        detail.GetProperty("event").GetProperty("status").GetInt32().Should().Be(0);
        detail.GetProperty("deliveries")[0].GetProperty("attempts").GetInt32().Should().Be(0);
        again.StatusCode.Should().Be(HttpStatusCode.Conflict, "it is no longer failed");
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
