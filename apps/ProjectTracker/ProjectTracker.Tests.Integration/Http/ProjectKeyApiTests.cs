using System.Net;
using System.Text.Json;
using FluentAssertions;
using ProjectTracker.Api.Services;
using ProjectTracker.Tests.Integration.Fixtures;

namespace ProjectTracker.Tests.Integration.Http;

/// <summary>
/// GU-117 task 5: a project's key (<c>/acme/projects/WEB</c>): stored in upper case, unique in its
/// organization, fixed once created, suggested from the name, found by the scope APIs, and the web
/// app's page words reserved as organization slugs.
/// </summary>
[Collection("Auth")]
public sealed class ProjectKeyApiTests : OrganizationApiTestBase
{
    public ProjectKeyApiTests(ProjectTrackerAuthFactory fixture) : base(fixture)
    {
    }

    [Fact]
    public async Task Create_AKeyInLowerCase_StoredInUpperCase()
    {
        var org = await SeedOrganizationAsync();

        var created = await CreateAsync(org, "Web Store", "web");

        created.StatusCode.Should().Be(HttpStatusCode.Created, await created.Content.ReadAsStringAsync());
        (await DataAsync(created)).GetProperty("key").GetString().Should().Be("WEB");
    }

    [Fact]
    public async Task Create_WithoutAKey_TheNamesSuggestion()
    {
        var org = await SeedOrganizationAsync();

        var created = await CreateAsync(org, "Mobile App", null);

        created.StatusCode.Should().Be(HttpStatusCode.Created, await created.Content.ReadAsStringAsync());
        (await DataAsync(created)).GetProperty("key").GetString().Should().Be("MA");
    }

    [Fact]
    public async Task Create_AKeyTakenInTheOrganization_KeyTaken_ButFreeInAnother()
    {
        var org = await SeedOrganizationAsync();
        var other = await SeedOrganizationAsync();
        (await CreateAsync(org, "First", "SAME")).StatusCode.Should().Be(HttpStatusCode.Created);

        var again = await CreateAsync(org, "Second", "same");
        var elsewhere = await CreateAsync(other, "Elsewhere", "SAME");

        again.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await ErrorCodeAsync(again)).Should().Be(ProjectTrackerErrorCodes.KeyTaken);
        elsewhere.StatusCode.Should().Be(HttpStatusCode.Created, "keys are unique within an organization");
    }

    [Theory]
    [InlineData("A")]
    [InlineData("1WEB")]
    [InlineData("WEB-1")]
    [InlineData("ABCDEFGHIJK")]
    public async Task Create_AKeyOfTheWrongForm_BadRequest(string key)
    {
        var org = await SeedOrganizationAsync();

        var response = await CreateAsync(org, "Bad key", key);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest, await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Update_WithoutAKey_KeepsIt()
    {
        var org = await SeedOrganizationAsync();
        var created = await DataAsync(await CreateAsync(org, "Fixed", "FIX"));
        var id = created.GetProperty("id").GetGuid();

        var renamed = await SendAsync(HttpMethod.Put, $"/api/projects/{id}", org.AdminToken, new { id, name = "Renamed" });

        renamed.StatusCode.Should().Be(HttpStatusCode.OK, await renamed.Content.ReadAsStringAsync());
        (await DataAsync(renamed)).GetProperty("key").GetString().Should().Be("FIX");
    }

    [Fact]
    public async Task Update_AnotherKey_ChangesIt_AndTheOldKeyStillFindsTheProject()
    {
        var org = await SeedOrganizationAsync();
        var id = (await DataAsync(await CreateAsync(org, "Shop", "OLD"))).GetProperty("id").GetGuid();

        var changed = await SendAsync(HttpMethod.Put, $"/api/projects/{id}", org.AdminToken, new { id, name = "Shop", key = "new" });
        var byOld = await SendAsync(HttpMethod.Get, $"/api/scopes/resolve?tenant=org-{org.Suffix}&level=project&key=old", org.AdminToken);
        var byNew = await SendAsync(HttpMethod.Get, $"/api/scopes/resolve?tenant=org-{org.Suffix}&level=project&key=NEW", org.AdminToken);

        changed.StatusCode.Should().Be(HttpStatusCode.OK, await changed.Content.ReadAsStringAsync());
        (await DataAsync(changed)).GetProperty("key").GetString().Should().Be("NEW");
        byOld.StatusCode.Should().Be(HttpStatusCode.OK, await byOld.Content.ReadAsStringAsync());
        (await DataAsync(byOld)).GetProperty("scope").GetProperty("scopeId").GetGuid().Should().Be(id);
        (await DataAsync(byOld)).GetProperty("scope").GetProperty("key").GetString().Should().Be("NEW", "the answer carries the key now, so the address is replaced");
        (await DataAsync(byNew)).GetProperty("scope").GetProperty("scopeId").GetGuid().Should().Be(id);
    }

    [Fact]
    public async Task Update_ARenamedProject_IsShownByTheScopeApisAtOnce()
    {
        var org = await SeedOrganizationAsync();
        var id = (await DataAsync(await CreateAsync(org, "Before", "BEF"))).GetProperty("id").GetGuid();
        // Fill the cached scope chain first
        (await SendAsync(HttpMethod.Get, $"/api/scopes/resolve?tenant=org-{org.Suffix}&level=project&key=BEF", org.AdminToken)).StatusCode.Should().Be(HttpStatusCode.OK);

        await SendAsync(HttpMethod.Put, $"/api/projects/{id}", org.AdminToken, new { id, name = "After", key = "AFT" });
        var resolved = await SendAsync(HttpMethod.Get, $"/api/scopes/resolve?tenant=org-{org.Suffix}&level=project&key=AFT", org.AdminToken);

        var scope = (await DataAsync(resolved)).GetProperty("scope");
        scope.GetProperty("name").GetString().Should().Be("After");
        scope.GetProperty("key").GetString().Should().Be("AFT");
    }

    [Fact]
    public async Task OldKey_CannotBeTakenByAnotherProject_ButTheSameProjectMayTakeItBack()
    {
        var org = await SeedOrganizationAsync();
        var first = (await DataAsync(await CreateAsync(org, "First", "ONE"))).GetProperty("id").GetGuid();
        await SendAsync(HttpMethod.Put, $"/api/projects/{first}", org.AdminToken, new { id = first, name = "First", key = "TWO" });
        var other = (await DataAsync(await CreateAsync(org, "Other", "OTH"))).GetProperty("id").GetGuid();

        var created = await CreateAsync(org, "Third", "one");
        var moved = await SendAsync(HttpMethod.Put, $"/api/projects/{other}", org.AdminToken, new { id = other, name = "Other", key = "ONE" });
        var back = await SendAsync(HttpMethod.Put, $"/api/projects/{first}", org.AdminToken, new { id = first, name = "First", key = "one" });

        created.StatusCode.Should().Be(HttpStatusCode.Conflict, await created.Content.ReadAsStringAsync());
        (await ErrorCodeAsync(created)).Should().Be(ProjectTrackerErrorCodes.KeyTaken);
        moved.StatusCode.Should().Be(HttpStatusCode.Conflict, await moved.Content.ReadAsStringAsync());
        back.StatusCode.Should().Be(HttpStatusCode.OK, await back.Content.ReadAsStringAsync());
        (await DataAsync(back)).GetProperty("key").GetString().Should().Be("ONE");
    }

    [Fact]
    public async Task KeySuggestion_AvoidsOldKeysToo()
    {
        var org = await SeedOrganizationAsync();
        var id = (await DataAsync(await CreateAsync(org, "Web Store", "WS"))).GetProperty("id").GetGuid();
        await SendAsync(HttpMethod.Put, $"/api/projects/{id}", org.AdminToken, new { id, name = "Web Store", key = "STORE" });

        var response = await SendAsync(HttpMethod.Get, "/api/projects/key-suggestion?name=Web%20Site", org.AdminToken);

        (await DataAsync(response)).GetString().Should().Be("WS2", "WS is an old key of Web Store");
    }

    [Fact]
    public async Task TheUniqueIndex_RefusesTheSameKeyForTwoProjects_EvenIfTheServiceCheckWasRacedPast()
    {
        var org = await SeedOrganizationAsync();
        await CreateAsync(org, "Racer", "RACE");
        var other = (await DataAsync(await CreateAsync(org, "Other", "OTHR"))).GetProperty("id").GetGuid();

        await using var app = Fixture.CreateAppDbContext();
        app.Set<ProjectTracker.Api.Entities.ProjectKey>().Add(new ProjectTracker.Api.Entities.ProjectKey { TenantId = org.TenantId, ProjectId = other, Key = "RACE" });
        var save = async () => await app.SaveChangesAsync();

        await save.Should().ThrowAsync<Microsoft.EntityFrameworkCore.DbUpdateException>();
    }

    [Fact]
    public async Task Delete_AProject_RemovesItsKeys_SoTheyAreFreeAgain()
    {
        var org = await SeedOrganizationAsync();
        var id = (await DataAsync(await CreateAsync(org, "Gone", "GONE"))).GetProperty("id").GetGuid();
        await SendAsync(HttpMethod.Put, $"/api/projects/{id}", org.AdminToken, new { id, name = "Gone", key = "AWAY" });

        (await SendAsync(HttpMethod.Delete, $"/api/projects/{id}", org.AdminToken)).StatusCode.Should().Be(HttpStatusCode.OK);
        var reuse = await CreateAsync(org, "Reuse", "GONE");

        reuse.StatusCode.Should().Be(HttpStatusCode.Created, await reuse.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task KeySuggestion_TheInitials_MadeUniqueWithANumber()
    {
        var org = await SeedOrganizationAsync();
        (await CreateAsync(org, "Web Store", "WS")).StatusCode.Should().Be(HttpStatusCode.Created);
        (await CreateAsync(org, "Web Shop", "WS2")).StatusCode.Should().Be(HttpStatusCode.Created);

        var response = await SendAsync(HttpMethod.Get, "/api/projects/key-suggestion?name=Web%20Site", org.AdminToken);

        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        (await DataAsync(response)).GetString().Should().Be("WS3");
    }

    [Fact]
    public async Task Scopes_AProjectFoundByItsKey_InTheChildrenSearchAndByResolve()
    {
        var org = await SeedOrganizationAsync();
        var id = (await DataAsync(await CreateAsync(org, $"Findable {org.Suffix}", "FINDME"))).GetProperty("id").GetGuid();

        var children = await SendAsync(HttpMethod.Get, $"/api/scopes/tenant/{org.TenantId}/children?level=project&SearchTerm=findme", org.AdminToken);
        var resolved = await SendAsync(HttpMethod.Get, $"/api/scopes/resolve?tenant=org-{org.Suffix}&level=project&key=findme", org.AdminToken);

        children.StatusCode.Should().Be(HttpStatusCode.OK, await children.Content.ReadAsStringAsync());
        var item = (await DataAsync(children)).GetProperty("items").EnumerateArray().Single();
        item.GetProperty("scopeId").GetGuid().Should().Be(id);
        item.GetProperty("key").GetString().Should().Be("FINDME");
        resolved.StatusCode.Should().Be(HttpStatusCode.OK, await resolved.Content.ReadAsStringAsync());
        (await DataAsync(resolved)).GetProperty("scope").GetProperty("scopeId").GetGuid().Should().Be(id);
    }

    [Fact]
    public async Task CreateOrganization_NamedLikeAPage_GetsTheNextSlug()
    {
        var org = await SeedOrganizationAsync();

        var response = await SendAsync(HttpMethod.Post, "/auth/organizations", org.AdminToken, new { organizationName = "Projects" });

        response.StatusCode.Should().Be(HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        (await BodyAsync(response)).GetProperty("slug").GetString().Should().MatchRegex("^projects-[0-9]+$");
    }

    private Task<HttpResponseMessage> CreateAsync(Organization org, string name, string? key)
        => SendAsync(HttpMethod.Post, "/api/projects", org.AdminToken, new { name, key });
}
