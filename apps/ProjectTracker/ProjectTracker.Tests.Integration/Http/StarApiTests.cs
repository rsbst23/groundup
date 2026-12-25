using System.Net;
using System.Text.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ProjectTracker.Api.Data;
using ProjectTracker.Api.Entities;
using ProjectTracker.Tests.Integration.Fixtures;

namespace ProjectTracker.Tests.Integration.Http;

/// <summary>
/// GU-122: <c>api/stars/projects</c>, a person's stars on projects. Each person sees only their own, each organization
/// only its own; a project the person may not read cannot be starred and its star is not listed (and comes back with
/// the access); deleting the project removes its stars; the list is oldest first with the project's current key and
/// name; the limit; the HTTP codes.
/// </summary>
[Collection("Auth")]
public sealed class StarApiTests : OrganizationApiTestBase
{
    public StarApiTests(ProjectTrackerAuthFactory fixture) : base(fixture)
    {
    }

    // ── helpers ──────────────────────────────────────────────────────────────────────────────────────────────────────

    private async Task<Guid> CreateProjectAsync(Organization org, string name, string key, int accessLevel = 0)
    {
        var response = await SendAsync(HttpMethod.Post, "/api/projects", org.AdminToken, new { name = $"{name} {org.Suffix}", key, accessLevel });
        response.StatusCode.Should().Be(HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        return (await DataAsync(response)).GetProperty("id").GetGuid();
    }

    private async Task<HttpResponseMessage> StarAsync(string token, Guid projectId)
        => await SendAsync(HttpMethod.Put, $"/api/stars/projects/{projectId}", token);

    private async Task<HttpResponseMessage> UnstarAsync(string token, Guid projectId)
        => await SendAsync(HttpMethod.Delete, $"/api/stars/projects/{projectId}", token);

    private async Task<List<JsonElement>> ListAsync(string token)
    {
        var response = await SendAsync(HttpMethod.Get, "/api/stars/projects", token);
        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return (await DataAsync(response)).EnumerateArray().ToList();
    }

    private static List<string> Keys(IEnumerable<JsonElement> stars) => stars.Select(s => s.GetProperty("key").GetString()!).ToList();

    private async Task<int> StoredStarsAsync(Guid projectId)
    {
        using var scope = Fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ProjectTrackerDbContext>();
        return await db.ProjectStars.IgnoreQueryFilters().CountAsync(s => s.ProjectId == projectId);
    }

    // ── star, list, unstar ───────────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Star_ThenList_OldestFirst_WithTheProjectsCurrentKeyAndName()
    {
        var org = await SeedOrganizationAsync();
        var alpha = await CreateProjectAsync(org, "Alpha", "ALP");
        var beta = await CreateProjectAsync(org, "Beta", "BET");

        var first = await StarAsync(org.AdminToken, beta);
        // The host's clock is the factory's fake one: move it, so the second star is later
        Fixture.TimeProvider.Advance(TimeSpan.FromSeconds(1));
        await StarAsync(org.AdminToken, alpha);
        var renamed = await SendAsync(HttpMethod.Put, $"/api/projects/{beta}", org.AdminToken, new { id = beta, name = $"Gamma {org.Suffix}", key = "GAM", accessLevel = 0 });
        var stars = await ListAsync(org.AdminToken);

        first.StatusCode.Should().Be(HttpStatusCode.OK, await first.Content.ReadAsStringAsync());
        var star = await DataAsync(first);
        star.GetProperty("projectId").GetGuid().Should().Be(beta);
        star.GetProperty("key").GetString().Should().Be("BET");
        renamed.StatusCode.Should().Be(HttpStatusCode.OK, await renamed.Content.ReadAsStringAsync());
        Keys(stars).Should().Equal(new[] { "GAM", "ALP" }, "oldest star first, with the key the project has now");
        stars[0].GetProperty("name").GetString().Should().Be($"Gamma {org.Suffix}");
    }

    [Fact]
    public async Task Star_Twice_KeepsOneStar_WithItsFirstTime()
    {
        var org = await SeedOrganizationAsync();
        var alpha = await CreateProjectAsync(org, "Alpha", "ALP");

        var first = await DataAsync(await StarAsync(org.AdminToken, alpha));
        var again = await StarAsync(org.AdminToken, alpha);

        again.StatusCode.Should().Be(HttpStatusCode.OK);
        (await DataAsync(again)).GetProperty("starredAt").GetDateTime().Should().Be(first.GetProperty("starredAt").GetDateTime());
        (await StoredStarsAsync(alpha)).Should().Be(1);
    }

    [Fact]
    public async Task Unstar_RemovesIt_AndAgain_IsStillOk()
    {
        var org = await SeedOrganizationAsync();
        var alpha = await CreateProjectAsync(org, "Alpha", "ALP");
        await StarAsync(org.AdminToken, alpha);

        var removed = await UnstarAsync(org.AdminToken, alpha);
        var again = await UnstarAsync(org.AdminToken, alpha);
        var unknown = await UnstarAsync(org.AdminToken, Guid.NewGuid());

        removed.StatusCode.Should().Be(HttpStatusCode.OK, await removed.Content.ReadAsStringAsync());
        again.StatusCode.Should().Be(HttpStatusCode.OK);
        unknown.StatusCode.Should().Be(HttpStatusCode.OK);
        (await ListAsync(org.AdminToken)).Should().BeEmpty();
    }

    // ── whose stars ──────────────────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task TwoPeoplesStars_StayApart_AndOneCannotRemoveTheOthers()
    {
        var org = await SeedOrganizationAsync();
        var open = await CreateProjectAsync(org, "Open", "OPN", accessLevel: 2);
        await StarAsync(org.AdminToken, open);

        var memberBefore = await ListAsync(org.MemberToken);
        await UnstarAsync(org.MemberToken, open);
        var adminAfter = await ListAsync(org.AdminToken);

        memberBefore.Should().BeEmpty("the admin's star is the admin's");
        Keys(adminAfter).Should().Equal("OPN");
    }

    [Fact]
    public async Task AnotherOrganization_SeesNoneOfTheseStars_AndCannotStarItsProjects()
    {
        var org = await SeedOrganizationAsync();
        var other = await SeedOrganizationAsync();
        var alpha = await CreateProjectAsync(org, "Alpha", "ALP");
        await StarAsync(org.AdminToken, alpha);

        var otherList = await ListAsync(other.AdminToken);
        var otherStar = await StarAsync(other.AdminToken, alpha);

        otherList.Should().BeEmpty();
        otherStar.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await StoredStarsAsync(alpha)).Should().Be(1);
    }

    // ── access ───────────────────────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task AProjectThePersonMayNotRead_CannotBeStarred_404AsAMissingOne()
    {
        var org = await SeedOrganizationAsync();
        var secret = await CreateProjectAsync(org, "Secret", "SEC");

        var refused = await StarAsync(org.MemberToken, secret);
        var missing = await StarAsync(org.MemberToken, Guid.NewGuid());

        refused.StatusCode.Should().Be(HttpStatusCode.NotFound);
        missing.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await StoredStarsAsync(secret)).Should().Be(0);
    }

    [Fact]
    public async Task LosingAccess_HidesTheStar_AndGettingItBack_ShowsItAgain()
    {
        // Limited: the organization's members read it without being members; Private closes it to them
        var org = await SeedOrganizationAsync();
        var limited = await CreateProjectAsync(org, "Limited", "LIM", accessLevel: 1);
        (await StarAsync(org.MemberToken, limited)).StatusCode.Should().Be(HttpStatusCode.OK);

        var closed = await SetAccessAsync(org, limited, "Limited", accessLevel: 0);
        var hidden = await ListAsync(org.MemberToken);
        var reopened = await SetAccessAsync(org, limited, "Limited", accessLevel: 1);
        var back = await ListAsync(org.MemberToken);

        closed.StatusCode.Should().Be(HttpStatusCode.OK, await closed.Content.ReadAsStringAsync());
        hidden.Should().BeEmpty();
        (await StoredStarsAsync(limited)).Should().Be(1, "the star is kept while hidden");
        reopened.StatusCode.Should().Be(HttpStatusCode.OK, await reopened.Content.ReadAsStringAsync());
        Keys(back).Should().Equal("LIM");
    }

    private Task<HttpResponseMessage> SetAccessAsync(Organization org, Guid projectId, string name, int accessLevel)
        => SendAsync(HttpMethod.Put, $"/api/projects/{projectId}", org.AdminToken, new { id = projectId, name = $"{name} {org.Suffix}", accessLevel });

    [Fact]
    public async Task DeletingTheProject_RemovesItsStars()
    {
        var org = await SeedOrganizationAsync();
        var open = await CreateProjectAsync(org, "Open", "OPN", accessLevel: 2);
        await StarAsync(org.AdminToken, open);
        await StarAsync(org.MemberToken, open);

        var deleted = await SendAsync(HttpMethod.Delete, $"/api/projects/{open}", org.AdminToken);

        deleted.StatusCode.Should().Be(HttpStatusCode.OK, await deleted.Content.ReadAsStringAsync());
        (await StoredStarsAsync(open)).Should().Be(0);
        (await ListAsync(org.AdminToken)).Should().BeEmpty();
    }

    // ── the limit ────────────────────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task TheHundredAndFirstStar_Is400StarLimitReached()
    {
        var org = await SeedOrganizationAsync();
        var last = await CreateProjectAsync(org, "Last", "LST");
        // 100 stars on projects made straight in the database (the API would take minutes)
        using (var scope = Fixture.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ProjectTrackerDbContext>();
            for (var i = 0; i < ProjectStar.MaxPerPerson; i++)
            {
                var project = new Project { Id = Guid.NewGuid(), TenantId = org.TenantId, Name = $"Bulk {i} {org.Suffix}", Key = $"BK{i:D3}" };
                db.Projects.Add(project);
                db.ProjectStars.Add(new ProjectStar { Id = Guid.NewGuid(), TenantId = org.TenantId, UserId = org.AdminId, ProjectId = project.Id, StarredAt = DateTime.UtcNow });
            }
            await db.SaveChangesAsync();
        }

        var refused = await StarAsync(org.AdminToken, last);
        var removed = await UnstarAsync(org.AdminToken, (await ListAsync(org.AdminToken))[0].GetProperty("projectId").GetGuid());
        var afterRemoving = await StarAsync(org.AdminToken, last);

        refused.StatusCode.Should().Be(HttpStatusCode.BadRequest, await refused.Content.ReadAsStringAsync());
        (await ErrorCodeAsync(refused)).Should().Be("STAR_LIMIT_REACHED");
        (await BodyAsync(refused)).GetProperty("fieldErrors").EnumerateArray().Select(f => f.GetProperty("field").GetString()).Should().Equal("projectId");
        removed.StatusCode.Should().Be(HttpStatusCode.OK);
        afterRemoving.StatusCode.Should().Be(HttpStatusCode.OK, "a star was removed first");
    }
}
