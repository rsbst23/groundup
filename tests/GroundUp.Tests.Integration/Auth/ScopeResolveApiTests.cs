using System.Net;
using System.Text.Json;
using FluentAssertions;
using GroundUp.Auth.Api.Middleware;
using GroundUp.Auth.Core;
using GroundUp.Core.Scopes;
using Microsoft.EntityFrameworkCore;

namespace GroundUp.Tests.Integration.Auth;

/// <summary>
/// GU-117 task 2: <c>GET /api/scopes/resolve</c> turns an address (an organization's slug, a level
/// and a key) into a scope and its chain. Not found and not allowed are the same 404, so an address
/// does not reveal a private team. On an organization's host, the host names the organization, and
/// only it and the organizations under it resolve.
/// </summary>
[Collection("AuthFlow")]
public sealed class ScopeResolveApiTests : TeamAccessTestBase
{
    public ScopeResolveApiTests(AuthFlowTestFixture fixture) : base(fixture)
    {
    }

    [Fact]
    public async Task Resolve_AnOrganizationBySlug_TheOrganizationAndSystem()
    {
        var org = await SeedOrganizationAsync();

        var resolved = await ResolvedAsync(await ResolveAsync($"tenant={Slug(org)}", org.MemberToken));

        resolved.GetProperty("scope").GetProperty("scopeId").GetGuid().Should().Be(org.TenantId);
        resolved.GetProperty("scope").GetProperty("key").GetString().Should().Be(Slug(org));
        LevelKeys(resolved).Should().Equal(ScopeLevelKeys.System);
    }

    [Fact]
    public async Task Resolve_AnEnterpriseOrganization_CarriesItsTag_AStandardOneNone()
    {
        // GU-69 part 3 (found walking TESTING.md Part 16): the gear shows Sign-in for an organization the address
        // resolves to only when it carries the enterprise tag, as lists already did
        var standard = await SeedOrganizationAsync();
        var enterprise = await SeedOrganizationAsync();
        await using (var context = Fixture.CreateAuthDbContext())
        {
            await context.Tenants.Where(t => t.Id == enterprise.TenantId)
                .ExecuteUpdateAsync(s => s.SetProperty(t => t.TenantType, GroundUp.Auth.Core.Enums.TenantType.Enterprise));
        }

        var resolvedEnterprise = await ResolvedAsync(await ResolveAsync($"tenant={Slug(enterprise)}", enterprise.MemberToken));
        var resolvedStandard = await ResolvedAsync(await ResolveAsync($"tenant={Slug(standard)}", standard.MemberToken));

        resolvedEnterprise.GetProperty("scope").GetProperty("tags").EnumerateArray().Select(t => t.GetString())
            .Should().Equal(TenantTags.Enterprise);
        var standardHasTags = resolvedStandard.GetProperty("scope").TryGetProperty("tags", out var tags) && tags.ValueKind != JsonValueKind.Null;
        standardHasTags.Should().BeFalse("a standard organization has no tags");
    }

    [Fact]
    public async Task Resolve_ATeamByKey_InAnyCase()
    {
        var org = await SeedOrganizationAsync();
        var team = await CreateTeamAsync(org, $"Alpha {org.Suffix}", "ALPHA");

        var resolved = await ResolvedAsync(await ResolveAsync($"tenant={Slug(org).ToUpperInvariant()}&level=team&key=alpha", org.AdminToken));

        resolved.GetProperty("scope").GetProperty("scopeId").GetGuid().Should().Be(team);
        resolved.GetProperty("scope").GetProperty("key").GetString().Should().Be("ALPHA", "the stored form, for the address");
        LevelKeys(resolved).Should().Equal(ScopeLevelKeys.Tenant, ScopeLevelKeys.System);
    }

    [Fact]
    public async Task Resolve_APrivateTeam_SameNotFoundAsAMissingKey()
    {
        var org = await SeedOrganizationAsync();
        await CreateTeamAsync(org, $"Private {org.Suffix}", "PRIV");

        var hidden = await ResolveAsync($"tenant={Slug(org)}&level=team&key=PRIV", org.MemberToken);
        var missing = await ResolveAsync($"tenant={Slug(org)}&level=team&key=NOPE", org.MemberToken);

        hidden.StatusCode.Should().Be(HttpStatusCode.NotFound);
        missing.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await MessageAsync(hidden)).Should().Be(await MessageAsync(missing));
    }

    [Fact]
    public async Task Resolve_AnOrganizationTheCallerIsNotIn_NotFound()
    {
        var org = await SeedOrganizationAsync();
        var other = await SeedOrganizationAsync();

        var response = await ResolveAsync($"tenant={Slug(other)}", org.MemberToken);

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Resolve_OnAnOrganizationsHost_WithoutTenant_TheHostsOrganization()
    {
        var org = await SeedOrganizationAsync();
        var team = await CreateTeamAsync(org, $"Hosted {org.Suffix}", "HOSTED");

        var organization = await ResolvedAsync(await ResolveAsync("", org.AdminToken, host: HostOf(org)));
        var inIt = await ResolvedAsync(await ResolveAsync("level=team&key=HOSTED", org.AdminToken, host: HostOf(org)));

        organization.GetProperty("scope").GetProperty("scopeId").GetGuid().Should().Be(org.TenantId);
        inIt.GetProperty("scope").GetProperty("scopeId").GetGuid().Should().Be(team);
    }

    [Fact]
    public async Task Resolve_OnAnOrganizationsHost_ItsChildOrganization_ButNotAnUnrelatedOne()
    {
        var org = await SeedOrganizationAsync();
        var other = await SeedOrganizationAsync();
        var child = await SeedChildOrganizationAsync(org);
        var childSlug = await SlugOfAsync(child);
        // A System Admin may enter every organization, so only the host's rule refuses the other one
        var adminId = await SeedUserAsync($"kc-resolve-admin-{org.Suffix}", $"resolve-admin-{org.Suffix}@example.com");
        await SeedSystemAdminAsync(adminId);
        var token = Fixture.GenerateTestToken(adminId);

        var childResolved = await ResolveAsync($"tenant={childSlug}", token, host: HostOf(org));
        var unrelated = await ResolveAsync($"tenant={Slug(other)}", token, host: HostOf(org));
        var unrelatedOnTheSharedHost = await ResolveAsync($"tenant={Slug(other)}", token);

        childResolved.StatusCode.Should().Be(HttpStatusCode.OK, await childResolved.Content.ReadAsStringAsync());
        LevelKeys(await ResolvedAsync(childResolved)).Should().Equal(ScopeLevelKeys.Tenant, ScopeLevelKeys.System);
        unrelated.StatusCode.Should().Be(HttpStatusCode.NotFound, "this host serves another organization");
        unrelatedOnTheSharedHost.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Resolve_System_ForASystemAdmin_NotFoundForOthers()
    {
        var org = await SeedOrganizationAsync();
        var adminId = await SeedUserAsync($"kc-resolve-sys-{org.Suffix}", $"resolve-sys-{org.Suffix}@example.com");
        await SeedSystemAdminAsync(adminId);

        var admin = await ResolveAsync("level=system", Fixture.GenerateTestToken(adminId));
        var member = await ResolveAsync("level=system", org.MemberToken);

        var system = await ResolvedAsync(admin);
        system.GetProperty("scope").GetProperty("levelKey").GetString().Should().Be(ScopeLevelKeys.System);
        system.GetProperty("scope").GetProperty("key").ValueKind.Should().Be(JsonValueKind.Null);
        system.GetProperty("chain").GetArrayLength().Should().Be(0);
        member.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Theory]
    [InlineData("tenant={slug}&level=team", null)]
    [InlineData("tenant={slug}&key=ALPHA", null)]
    [InlineData("tenant={slug}&level=tenant&key=x", AuthErrorCodes.LevelNotUnderTenant)]
    [InlineData("level=team&key=ALPHA", AuthErrorCodes.TenantRequired)]
    [InlineData("", AuthErrorCodes.TenantRequired)]
    [InlineData("level=system&key=x", null)]
    public async Task Resolve_AnIncompleteAddress_BadRequest(string query, string? errorCode)
    {
        var org = await SeedOrganizationAsync();

        var response = await ResolveAsync(query.Replace("{slug}", Slug(org)), org.AdminToken);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest, await response.Content.ReadAsStringAsync());
        if (errorCode is not null)
        {
            (await ErrorCodeAsync(response)).Should().Be(errorCode);
        }
    }

    [Fact]
    public async Task Resolve_SignedOut_Unauthorized()
    {
        var response = await Client.GetAsync("/api/scopes/resolve?tenant=anything");

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Resolve_WithTheScopeHeaderOfAScopeTheCallerCannotEnter_StillResolves()
    {
        var org = await SeedOrganizationAsync();
        var other = await SeedOrganizationAsync();
        var otherTeam = await CreateTeamAsync(other, $"Elsewhere {other.Suffix}", "ELSE");

        var request = CreateBearerRequest(HttpMethod.Get, $"/api/scopes/resolve?tenant={Slug(org)}", org.MemberToken);
        request.Headers.Add(RequestScopeResolutionMiddleware.HeaderName, $"team:{otherTeam}");
        var response = await Client.SendAsync(request);

        response.StatusCode.Should().Be(HttpStatusCode.OK, "the tab's old scope does not matter when resolving a new address");
    }

    private static string Slug(Organization org) => $"admin-org-{org.Suffix}";

    private static string HostOf(Organization org) => $"{Slug(org)}.{AuthFlowTestFixture.TestDefaultDomain}";

    private Task<HttpResponseMessage> ResolveAsync(string query, string token, string? host = null)
    {
        var request = CreateBearerRequest(HttpMethod.Get, $"/api/scopes/resolve?{query}", token);
        if (host is not null)
        {
            request.Headers.Host = host;
        }

        return Client.SendAsync(request);
    }

    private static async Task<JsonElement> ResolvedAsync(HttpResponseMessage response)
    {
        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return await DataAsync(response);
    }

    private static List<string?> LevelKeys(JsonElement resolved)
        => resolved.GetProperty("chain").EnumerateArray().Select(n => n.GetProperty("levelKey").GetString()).ToList();

    private static async Task<string?> MessageAsync(HttpResponseMessage response)
        => (await BodyAsync(response)).GetProperty("message").GetString();

    private async Task<string> SlugOfAsync(Guid tenantId)
    {
        await using var context = Fixture.CreateAuthDbContext();
        return await context.Tenants.Where(t => t.Id == tenantId).Select(t => t.Slug).SingleAsync();
    }

    private async Task SeedSystemAdminAsync(Guid userId)
    {
        await using var context = Fixture.CreateAuthDbContext();
        var systemAdminId = await context.Roles
            .Where(r => r.IsBuiltIn && r.Name == AuthRoleNames.SystemAdmin)
            .Select(r => r.Id)
            .SingleAsync();
        context.Memberships.Add(GroundUp.Tests.Integration.Scopes.TestLevels.Membership(userId, ScopeIds.System));
        context.UserRoles.Add(GroundUp.Tests.Integration.Scopes.TestLevels.Assignment(userId, systemAdminId, ScopeIds.System));
        await context.SaveChangesAsync();
    }
}
