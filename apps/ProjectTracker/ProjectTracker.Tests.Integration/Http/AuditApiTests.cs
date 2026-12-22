using System.Net;
using System.Security.Claims;
using System.Text.Json;
using FluentAssertions;
using GroundUp.Events.Outbox;
using Microsoft.Extensions.DependencyInjection;
using ProjectTracker.Tests.Integration.Fixtures;

namespace ProjectTracker.Tests.Integration.Http;

/// <summary>
/// GU-39 in Project Tracker: an issue's History from its events (created, then each change with old and new values, who
/// by name), refused like the issue; a project's key change as a manual entry beside the update; the audit log by
/// organization. The test host's worker does not run on its own; each test delivers what is due.
/// </summary>
[Collection("Auth")]
public sealed class AuditApiTests : OrganizationApiTestBase
{
    public AuditApiTests(ProjectTrackerAuthFactory fixture) : base(fixture)
    {
    }

    private async Task DeliverAsync()
    {
        var dispatcher = Fixture.Services.GetRequiredService<IOutboxDispatcher>();
        for (var i = 0; i < 50 && (await dispatcher.DeliverDueAsync()).Taken > 0; i++)
        {
        }
    }

    /// <summary>The admin's token with their name, as a session token carries it.</summary>
    private string Named(Organization org) => Fixture.GenerateTestToken(org.AdminId, org.TenantId, additionalClaims: [new Claim("name", "Admin")]);

    private async Task<(Organization Org, Guid ProjectId)> SeedAsync(string key, int accessLevel = 0)
    {
        var org = await SeedOrganizationAsync();
        var response = await SendAsync(HttpMethod.Post, "/api/projects", org.AdminToken, new { name = $"Audit {key} {org.Suffix}", key, accessLevel });
        response.StatusCode.Should().Be(HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        return (org, (await DataAsync(response)).GetProperty("id").GetGuid());
    }

    private static List<JsonElement> Items(JsonElement page) => page.GetProperty("items").EnumerateArray().ToList();

    [Fact]
    public async Task History_HasTheCreationAndEachChange_WithOldAndNewValues_AndWho()
    {
        var (org, projectId) = await SeedAsync("AUH");
        var token = Named(org);
        (await SendAsync(HttpMethod.Post, $"/api/projects/{projectId}/issues", token, new { title = "Audited", priority = 1 })).StatusCode.Should().Be(HttpStatusCode.Created);
        (await SendAsync(HttpMethod.Put, "/api/issues/AUH-1", token, new { title = "Audited", priority = 4 })).StatusCode.Should().Be(HttpStatusCode.OK);

        var before = await DataAsync(await SendAsync(HttpMethod.Get, "/api/issues/AUH-1/history", token));
        await DeliverAsync();
        var history = await DataAsync(await SendAsync(HttpMethod.Get, "/api/issues/AUH-1/history", token));

        Items(before).Should().BeEmpty("entries are written when the events are delivered");
        var entries = Items(history);
        entries.Select(e => e.GetProperty("action").GetString()).Should().Equal("created", "updated");
        entries.Should().OnlyContain(e => e.GetProperty("userName").GetString() == "Admin" && e.GetProperty("recordLabel").GetString() == "AUH-1");
        entries[0].GetProperty("values").GetProperty("title").GetString().Should().Be("Audited");
        var change = entries[1].GetProperty("values").EnumerateArray().Single(c => c.GetProperty("field").GetString() == "priority");
        (change.GetProperty("oldValue").GetInt32(), change.GetProperty("newValue").GetInt32()).Should().Be((1, 4));
    }

    [Fact]
    public async Task History_IsRefusedLikeTheIssue()
    {
        // Private: the organization's member is not in it
        var (org, projectId) = await SeedAsync("AUP");
        await SendAsync(HttpMethod.Post, $"/api/projects/{projectId}/issues", org.AdminToken, new { title = "Private" });

        var member = await SendAsync(HttpMethod.Get, "/api/issues/AUP-1/history", org.MemberToken);
        var missing = await SendAsync(HttpMethod.Get, "/api/issues/AUP-99/history", org.AdminToken);

        member.StatusCode.Should().Be(HttpStatusCode.NotFound);
        missing.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task AProjectKeyChange_IsAManualEntry_BesideTheUpdate()
    {
        var (org, projectId) = await SeedAsync("AUK");
        var token = Named(org);

        var changed = await SendAsync(HttpMethod.Put, $"/api/projects/{projectId}", token, new { id = projectId, name = $"Audit AUK {org.Suffix}", key = "AUX" });
        await DeliverAsync();
        var log = await DataAsync(await SendAsync(HttpMethod.Get, $"/api/audit?pageSize=100&filters[recordType]=Project&filters[recordId]={projectId}", token));

        changed.StatusCode.Should().Be(HttpStatusCode.OK, await changed.Content.ReadAsStringAsync());
        var entries = Items(log);
        var manual = entries.Single(e => e.GetProperty("action").GetString() == "project.key-changed");
        manual.GetProperty("description").GetString().Should().Be("changed the project key from AUK to AUX");
        manual.GetProperty("userName").GetString().Should().Be("Admin");
        manual.GetProperty("values").GetProperty("newKey").GetString().Should().Be("AUX");
        var update = entries.Single(e => e.GetProperty("action").GetString() == "updated");
        update.GetProperty("values").EnumerateArray().Select(c => c.GetProperty("field").GetString()).Should().Contain("key");
    }

    [Fact]
    public async Task TheAuditLog_ShowsAnOrganizationsOwnEntries_AndAMemberNone()
    {
        var (org, projectId) = await SeedAsync("AUL");
        var (other, otherProject) = await SeedAsync("AUO");
        await SendAsync(HttpMethod.Post, $"/api/projects/{projectId}/issues", org.AdminToken, new { title = "Ours" });
        await SendAsync(HttpMethod.Post, $"/api/projects/{otherProject}/issues", other.AdminToken, new { title = "Theirs" });
        await DeliverAsync();

        var admin = await DataAsync(await SendAsync(HttpMethod.Get, "/api/audit?pageSize=100&filters[recordType]=Issue", org.AdminToken));
        var member = await DataAsync(await SendAsync(HttpMethod.Get, "/api/audit", org.MemberToken));

        Items(admin).Select(e => e.GetProperty("recordLabel").GetString()).Should().Equal("AUL-1");
        Items(member).Should().BeEmpty("a member without audit.read sees none");
    }
}
