using System.Net;
using FluentAssertions;
using GroundUp.Data.Postgres.Outbox;
using GroundUp.Events.Outbox;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ProjectTracker.Api.Dev;
using ProjectTracker.Tests.Integration.Fixtures;

namespace ProjectTracker.Tests.Integration.Http;

/// <summary>
/// GU-125, the events demo: something responds to issue events (the assignment notice, through the outbox), delivery
/// can be paused and resumed, and a listener made to fail is retried and then delivers once. The test host's worker
/// does not run on its own; each test runs its rounds.
/// </summary>
[Collection("Auth")]
public sealed class DevEventsApiTests : OrganizationApiTestBase
{
    private const string Notice = "ProjectTracker.Api.Dev.IssueAssignedNotice";

    public DevEventsApiTests(ProjectTrackerAuthFactory fixture) : base(fixture)
    {
    }

    private IOutboxDispatcher Dispatcher => Fixture.Services.GetRequiredService<IOutboxDispatcher>();

    private DevMailbox Mailbox => Fixture.Services.GetRequiredService<DevMailbox>();

    /// <summary>Delivers everything due, so earlier tests' waiting events do not share this test's rounds.</summary>
    private async Task DrainAsync()
    {
        for (var i = 0; i < 50 && (await Dispatcher.DeliverDueAsync()).Taken > 0; i++)
        {
        }
    }

    private async Task<(Organization Org, Guid ProjectId)> SeedAsync(string key)
    {
        var org = await SeedOrganizationAsync();
        var response = await SendAsync(HttpMethod.Post, "/api/projects", org.AdminToken, new { name = $"Dev events {org.Suffix}", key });
        response.StatusCode.Should().Be(HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        return (org, (await DataAsync(response)).GetProperty("id").GetGuid());
    }

    private async Task CreateAssignedAsync(Organization org, Guid projectId, string title)
    {
        var response = await SendAsync(HttpMethod.Post, $"/api/projects/{projectId}/issues", org.AdminToken, new { title, assigneeId = org.AdminId });
        response.StatusCode.Should().Be(HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
    }

    private List<DevNotice> NoticesFor(string key) => Mailbox.Notices().Where(n => n.IssueKey == key).ToList();

    private async Task<OutboxDelivery> NoticeDeliveryAsync(Organization org, string label)
    {
        await using var context = Fixture.CreateAppDbContext();
        var stored = await context.Set<OutboxEvent>().AsNoTracking()
            .SingleAsync(e => e.TenantId == org.TenantId && e.RecordLabel == label && e.Type.Contains("EntityCreatedEvent"));
        return await context.Set<OutboxDelivery>().AsNoTracking().SingleAsync(d => d.EventId == stored.Id && d.Listener == Notice);
    }

    [Fact]
    public async Task AnAssignment_IsAnsweredByOneNotice_FromTheOutbox_AndOtherChangesSendNone()
    {
        var (org, projectId) = await SeedAsync("DNA");
        await DrainAsync();
        await CreateAssignedAsync(org, projectId, "Assigned at once");
        var unassigned = await SendAsync(HttpMethod.Post, $"/api/projects/{projectId}/issues", org.AdminToken, new { title = "Later" });
        unassigned.StatusCode.Should().Be(HttpStatusCode.Created);

        NoticesFor("DNA-1").Should().BeEmpty("nothing is delivered before the worker runs");
        await DrainAsync();
        await SendAsync(HttpMethod.Put, "/api/issues/DNA-1", org.AdminToken, new { title = "Renamed", assigneeId = org.AdminId });
        await SendAsync(HttpMethod.Put, "/api/issues/DNA-2", org.AdminToken, new { title = "Later", assigneeId = org.AdminId });
        await DrainAsync();

        NoticesFor("DNA-1").Should().ContainSingle("renaming an assigned issue sends nothing")
            .Which.Subject.Should().Be("DNA-1 was assigned to you: Assigned at once");
        NoticesFor("DNA-2").Should().ContainSingle().Which.UserId.Should().Be(org.AdminId);
        (await NoticeDeliveryAsync(org, "DNA-1")).Status.Should().Be(OutboxDeliveryStatus.Delivered);
    }

    [Fact]
    public async Task Paused_TheChangeIsSaved_AndItsEventWaits_ThenOnResumeItIsDeliveredOnce()
    {
        var (org, projectId) = await SeedAsync("DNP");
        await DrainAsync();
        try
        {
            var paused = await SendAsync(HttpMethod.Post, "/api/dev/events/pause", org.AdminToken);
            paused.StatusCode.Should().Be(HttpStatusCode.OK, await paused.Content.ReadAsStringAsync());
            (await DataAsync(paused)).GetProperty("paused").GetBoolean().Should().BeTrue();
            await CreateAssignedAsync(org, projectId, "While paused");

            (await Dispatcher.DeliverDueAsync()).Taken.Should().Be(0);
            NoticesFor("DNP-1").Should().BeEmpty();
            (await NoticeDeliveryAsync(org, "DNP-1")).Status.Should().Be(OutboxDeliveryStatus.Waiting);
        }
        finally
        {
            (await SendAsync(HttpMethod.Post, "/api/dev/events/resume", org.AdminToken)).StatusCode.Should().Be(HttpStatusCode.OK);
        }

        await DrainAsync();
        await DrainAsync();
        NoticesFor("DNP-1").Should().ContainSingle();
    }

    [Fact]
    public async Task AListenerMadeToFailTwice_IsRetried_ThenDeliversOnce()
    {
        var (org, projectId) = await SeedAsync("DNF");
        await DrainAsync();
        try
        {
            var listed = await DataAsync(await SendAsync(HttpMethod.Get, "/api/dev/events", org.AdminToken));
            listed.GetProperty("listeners").EnumerateArray().Select(l => l.GetProperty("listener").GetString()).Should().Contain(Notice);
            var set = await SendAsync(HttpMethod.Post, "/api/dev/events/faults", org.AdminToken, new { listener = Notice, count = 2 });
            set.StatusCode.Should().Be(HttpStatusCode.OK, await set.Content.ReadAsStringAsync());
            await CreateAssignedAsync(org, projectId, "Fails twice");

            for (var attempt = 1; attempt <= 2; attempt++)
            {
                (await Dispatcher.DeliverDueAsync()).Retrying.Should().Be(1, $"attempt {attempt} fails on purpose");
                var failing = await NoticeDeliveryAsync(org, "DNF-1");
                failing.Attempts.Should().Be(attempt);
                failing.LastError.Should().Contain(DevListenerFaults.Message);
                await DueNowAsync(failing.Id);
            }
            (await Dispatcher.DeliverDueAsync()).Delivered.Should().Be(1);
        }
        finally
        {
            Fixture.Services.GetRequiredService<DevListenerFaults>().Clear();
        }

        NoticesFor("DNF-1").Should().ContainSingle();
        var delivered = await NoticeDeliveryAsync(org, "DNF-1");
        delivered.Status.Should().Be(OutboxDeliveryStatus.Delivered);
        delivered.Attempts.Should().Be(2, "two failed attempts, then the delivery");
    }

    [Fact]
    public async Task Faults_AnUnknownListener_OrTooMany_Are400_AndSignedOut401()
    {
        var org = await SeedOrganizationAsync();

        var unknown = await SendAsync(HttpMethod.Post, "/api/dev/events/faults", org.AdminToken, new { listener = "Nope", count = 1 });
        var tooMany = await SendAsync(HttpMethod.Post, "/api/dev/events/faults", org.AdminToken, new { listener = Notice, count = 11 });
        var anonymous = await Client.GetAsync("/api/dev/events");

        unknown.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        tooMany.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        anonymous.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    /// <summary>The retry's wait passes: the delivery is due now (tests do not sleep).</summary>
    private async Task DueNowAsync(Guid deliveryId)
    {
        await using var context = Fixture.CreateAppDbContext();
        // The app's clock (the test host may replace it), which the worker compares with
        var due = Fixture.Services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime.AddSeconds(-1);
        await context.Database.ExecuteSqlInterpolatedAsync(
            $"""UPDATE "ProjectTrackerOutboxDeliveries" SET "NextAttemptAt" = {due} WHERE "Id" = {deliveryId}""");
    }
}
