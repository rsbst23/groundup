using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using GroundUp.Auth.Api.Middleware;
using GroundUp.Auth.Core;
using GroundUp.Auth.Core.Entities;
using GroundUp.Auth.Core.Enums;
using GroundUp.Core.Abstractions;
using GroundUp.Core.Dtos.Settings;
using GroundUp.Core.Entities.Scopes;
using GroundUp.Core.Enums;
using GroundUp.Core.Scopes;
using GroundUp.Data.Postgres;
using GroundUp.Services.Settings;
using GroundUp.Tests.Integration.Scopes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace GroundUp.Tests.Integration.Auth;

/// <summary>
/// GU-91 task 3 through the sample app: a setting along the request's chain and per child below it,
/// what the caller may read and change there, two tabs reading two scopes, and the paged list.
/// </summary>
[Collection("AuthFlow")]
public sealed class SettingsTreeApiTests : AdminApiTestBase, IAsyncLifetime
{
    private const string Header = RequestScopeResolutionMiddleware.HeaderName;
    private readonly string _key = $"test.settings.tree.{Guid.NewGuid():N}"[..40];
    private Guid _teamLevelId;

    public SettingsTreeApiTests(AuthFlowTestFixture fixture) : base(fixture)
    {
    }

    public async Task InitializeAsync()
    {
        using var scope = Fixture.Services.CreateScope();
        var ensured = await Unrestricted(scope.ServiceProvider).EnsureDefinitionAsync(new EnsureSettingDefinitionRequest(
            _key, SettingDataType.Int, "1", "Tree probe", null, null, "test.settings", "Test settings",
            [ScopeLevelKeys.System, ScopeLevelKeys.Tenant, "team"]));
        ensured.Success.Should().BeTrue(ensured.Message);
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task Chain_FromATeam_SystemFirstWithSourcesAndOnlyTheTeamEditable()
    {
        var org = await SeedOrganizationAsync();
        var team = await CreateTeamAsync(org, "A");
        (await PutAsync(org.AdminToken, TenantScope(org), TestLevels.TenantId, org.TenantId, "5")).StatusCode.Should().Be(HttpStatusCode.OK);

        var chain = await DataOf(await GetInAsync($"/api/settings/{_key}/values", org.AdminToken, team.Header));

        var nodes = chain.GetProperty("chain").EnumerateArray().ToList();
        nodes.Select(n => n.GetProperty("levelKey").GetString()).Should().Equal(ScopeLevelKeys.System, ScopeLevelKeys.Tenant, "team");
        nodes[1].GetProperty("value").GetString().Should().Be("5");
        nodes[2].GetProperty("hasValue").GetBoolean().Should().BeFalse();
        nodes[2].GetProperty("effectiveValue").GetString().Should().Be("5");
        nodes[2].GetProperty("sourceLevelKey").GetString().Should().Be(ScopeLevelKeys.Tenant);
        nodes.Select(n => n.GetProperty("canEdit").GetBoolean()).Should().Equal(false, false, true);
        // A Tenant Admin may not read settings at System: shown, without values
        nodes[0].GetProperty("canRead").GetBoolean().Should().BeFalse();
        nodes[0].GetProperty("effectiveValue").ValueKind.Should().Be(JsonValueKind.Null);
    }

    [Fact]
    public async Task Chain_ReadOnlyAtTheTeam_ScopesAboveSayOnlyThatAValueIsSet()
    {
        var org = await SeedOrganizationAsync();
        var team = await CreateTeamAsync(org, "A");
        await AddToTeamAsync(org, team, org.MemberId);
        await GrantAtTeamAsync(org, team, org.MemberId, await RoleWithKeysAsync(org, "team", PermissionKeysAuth.SettingsRead));
        await PutAsync(org.AdminToken, TenantScope(org), TestLevels.TenantId, org.TenantId, "6");

        var chain = await DataOf(await GetInAsync($"/api/settings/{_key}/values", org.MemberToken, team.Header));

        var tenant = chain.GetProperty("chain").EnumerateArray().Single(n => n.GetProperty("levelKey").GetString() == ScopeLevelKeys.Tenant);
        tenant.GetProperty("canRead").GetBoolean().Should().BeFalse();
        tenant.GetProperty("hasValue").GetBoolean().Should().BeTrue();
        tenant.GetProperty("value").ValueKind.Should().Be(JsonValueKind.Null);
        var here = chain.GetProperty("chain").EnumerateArray().Last();
        here.GetProperty("effectiveValue").GetString().Should().Be("6", "the value that applies here is readable");
        here.GetProperty("canEdit").GetBoolean().Should().BeFalse();
    }

    [Fact]
    public async Task Chain_WithoutReadRights_PermissionRequired()
    {
        var org = await SeedOrganizationAsync();

        var response = await GetInAsync($"/api/settings/{_key}/values", org.MemberToken, TenantScope(org).Header);

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await ErrorCodeAsync(response)).Should().Be("PERMISSION_REQUIRED");
    }

    [Fact]
    public async Task Children_TenantAdmin_EveryTeam_AndOverridesOnly()
    {
        var org = await SeedOrganizationAsync();
        var caseA = await CreateTeamAsync(org, "A");
        var caseB = await CreateTeamAsync(org, "B");
        (await PutAsync(org.AdminToken, caseB, _teamLevelId, caseB.ScopeId, "9")).StatusCode.Should().Be(HttpStatusCode.OK);
        (await PutAsync(org.AdminToken, TenantScope(org), TestLevels.TenantId, org.TenantId, "4")).StatusCode.Should().Be(HttpStatusCode.OK);

        var all = await ChildrenAsync(org.AdminToken, org, overridesOnly: false);
        var overrides = await ChildrenAsync(org.AdminToken, org, overridesOnly: true);

        all.Select(c => c.GetProperty("scopeId").GetGuid()).Should().BeEquivalentTo([caseA.ScopeId, caseB.ScopeId]);
        var a = all.Single(c => c.GetProperty("scopeId").GetGuid() == caseA.ScopeId);
        a.GetProperty("effectiveValue").GetString().Should().Be("4", "case A inherits the organization's value");
        a.GetProperty("canEdit").GetBoolean().Should().BeTrue();
        overrides.Select(c => c.GetProperty("scopeId").GetGuid()).Should().Equal(caseB.ScopeId);
        overrides[0].GetProperty("value").GetString().Should().Be("9");
    }

    [Fact]
    public async Task ChainAndChildren_CarryEachScopesKey()
    {
        var org = await SeedOrganizationAsync();
        var team = await CreateTeamAsync(org, "Keyed", "KEYED");

        var chain = (await DataOf(await GetInAsync($"/api/settings/{_key}/values", org.AdminToken, team.Header)))
            .GetProperty("chain").EnumerateArray().ToList();
        var children = await ChildrenAsync(org.AdminToken, org, overridesOnly: false);

        chain.Select(n => n.GetProperty("key").GetString()).Should().Equal(null, $"admin-org-{org.Suffix}", "KEYED");
        children.Single().GetProperty("key").GetString().Should().Be("KEYED");
    }

    [Fact]
    public async Task Children_ReadBelow_SeesTeamsItIsNotIn_ReadOnly()
    {
        var org = await SeedOrganizationAsync();
        var caseA = await CreateTeamAsync(org, "A");
        var caseB = await CreateTeamAsync(org, "B");
        await GrantPermissionsAsync(org, org.MemberId, PermissionKeysAuth.SettingsRead, PermissionKeysAuth.SettingsReadBelow);

        var children = await ChildrenAsync(org.MemberToken, org, overridesOnly: false);

        children.Select(c => c.GetProperty("scopeId").GetGuid()).Should().BeEquivalentTo([caseA.ScopeId, caseB.ScopeId]);
        children.Should().OnlyContain(c => c.GetProperty("canRead").GetBoolean() && !c.GetProperty("canEdit").GetBoolean());
    }

    [Fact]
    public async Task Children_ReadAtTheTenantOnly_OnlyTheTeamsItIsIn()
    {
        var org = await SeedOrganizationAsync();
        var caseA = await CreateTeamAsync(org, "A");
        await CreateTeamAsync(org, "B");
        await AddToTeamAsync(org, caseA, org.MemberId);
        await GrantPermissionsAsync(org, org.MemberId, PermissionKeysAuth.SettingsRead);

        var children = await ChildrenAsync(org.MemberToken, org, overridesOnly: false);

        children.Select(c => c.GetProperty("scopeId").GetGuid()).Should().Equal(caseA.ScopeId);
    }

    [Fact]
    public async Task Children_OfAScopeAboveTheRequestScope_NotFound()
    {
        var org = await SeedOrganizationAsync();
        var team = await CreateTeamAsync(org, "A");

        var response = await GetInAsync(ChildrenUrl(org, false), org.AdminToken, team.Header);

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task TwoScopesOneToken_EachReadsItsOwnEffectiveValue()
    {
        var org = await SeedOrganizationAsync();
        var caseA = await CreateTeamAsync(org, "A");
        var caseB = await CreateTeamAsync(org, "B");
        (await PutAsync(org.AdminToken, caseA, _teamLevelId, caseA.ScopeId, "7")).StatusCode.Should().Be(HttpStatusCode.OK);

        var inA = await DataOf(await GetInAsync($"/api/settings/{_key}", org.AdminToken, caseA.Header));
        var inB = await DataOf(await GetInAsync($"/api/settings/{_key}", org.AdminToken, caseB.Header));

        inA.GetInt32().Should().Be(7);
        inB.GetInt32().Should().Be(1);
    }

    [Fact]
    public async Task List_Paged_SearchedByKey_WithItsSource()
    {
        var org = await SeedOrganizationAsync();
        (await PutAsync(org.AdminToken, TenantScope(org), TestLevels.TenantId, org.TenantId, "3")).StatusCode.Should().Be(HttpStatusCode.OK);

        var response = await GetInAsync($"/api/settings?searchTerm={_key}", org.AdminToken, TenantScope(org).Header);

        var page = await DataOf(response);
        var item = page.GetProperty("items").EnumerateArray().Should().ContainSingle().Subject;
        item.GetProperty("effectiveValue").GetString().Should().Be("3");
        item.GetProperty("sourceLevelKey").GetString().Should().Be(ScopeLevelKeys.Tenant);
        item.GetProperty("sourceName").GetString().Should().StartWith("Admin Org");
        response.Headers.GetValues("X-Total-Count").Should().Equal("1");
    }

    // ── Helpers ───────────────────────────────────────────────────

    private sealed record Scope(string Header, Guid ScopeId);

    private static Scope TenantScope(Organization org) => new($"tenant:{org.TenantId}", org.TenantId);

    private static ISettingsService Unrestricted(IServiceProvider provider)
        => ActivatorUtilities.CreateInstance<SettingsService>(provider, new AllowAllSettingsAuthorizer());

    private string ChildrenUrl(Organization org, bool overridesOnly)
        => $"/api/settings/{_key}/values/children?parentLevel=tenant&parentScopeId={org.TenantId}&level=team&overridesOnly={overridesOnly}";

    private async Task<List<JsonElement>> ChildrenAsync(string token, Organization org, bool overridesOnly)
        => (await DataOf(await GetInAsync(ChildrenUrl(org, overridesOnly), token, TenantScope(org).Header)))
            .GetProperty("items").EnumerateArray().ToList();

    private Task<HttpResponseMessage> GetInAsync(string url, string token, string scope)
    {
        var request = CreateBearerRequest(HttpMethod.Get, url, token);
        request.Headers.Add(Header, scope);
        return Client.SendAsync(request);
    }

    private static async Task<JsonElement> DataOf(HttpResponseMessage response)
    {
        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return await DataAsync(response);
    }

    private Task<HttpResponseMessage> PutAsync(string token, Scope from, Guid levelId, Guid scopeId, string value)
    {
        var request = CreateBearerRequest(HttpMethod.Put, $"/api/settings/{_key}", token);
        request.Headers.Add(Header, from.Header);
        request.Content = JsonContent.Create(new SetSettingValueDto(value, levelId, scopeId));
        return Client.SendAsync(request);
    }

    private async Task<Scope> CreateTeamAsync(Organization org, string name, string? key = null)
    {
        var created = await SendAsync(HttpMethod.Post, "/api/teams", org.AdminToken, new { name = $"{name} {org.Suffix}", key });
        created.StatusCode.Should().Be(HttpStatusCode.Created, await created.Content.ReadAsStringAsync());
        var id = (await DataAsync(created)).GetProperty("id").GetGuid();
        if (_teamLevelId == Guid.Empty)
        {
            using var scope = Fixture.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<GroundUpDbContext>();
            _teamLevelId = await db.Set<ScopeLevel>().Where(l => l.Key == "team").Select(l => l.Id).SingleAsync();
        }

        return new Scope($"team:{id}", id);
    }

    private async Task AddToTeamAsync(Organization org, Scope team, Guid userId)
    {
        var request = CreateBearerRequest(HttpMethod.Post, "/api/members", org.AdminToken);
        request.Headers.Add(Header, team.Header);
        request.Content = JsonContent.Create(new { userId });
        var added = await Client.SendAsync(request);
        added.StatusCode.Should().Be(HttpStatusCode.Created, await added.Content.ReadAsStringAsync());
    }

    private async Task<Guid> RoleWithKeysAsync(Organization org, string levelKey, params string[] keys)
    {
        var created = await SendAsync(HttpMethod.Post, "/api/roles", org.AdminToken,
            new { name = $"Tree {Guid.NewGuid():N}", assignableLevelKey = levelKey });
        created.StatusCode.Should().Be(HttpStatusCode.Created, await created.Content.ReadAsStringAsync());
        var roleId = (await DataAsync(created)).GetProperty("id").GetGuid();

        await using var context = Fixture.CreateAuthDbContext();
        var policy = new Policy { Name = $"Seeded {Guid.NewGuid():N}", OwnerLevelId = TestLevels.TenantId, OwnerScopeId = org.TenantId };
        context.Policies.Add(policy);
        foreach (var key in keys)
        {
            context.Set<PolicyPermission>().Add(new PolicyPermission { Policy = policy, PermissionId = await EnsurePermissionAsync(key), Effect = PermissionEffect.Allow });
        }

        context.Set<RolePolicy>().Add(new RolePolicy { RoleId = roleId, Policy = policy });
        await context.SaveChangesAsync();
        return roleId;
    }

    private async Task GrantAtTeamAsync(Organization org, Scope team, Guid userId, Guid roleId)
    {
        var granted = await SendAsync(HttpMethod.Post,
            $"/api/members/{userId}/roles/{roleId}?level=team&scope={team.ScopeId}", org.AdminToken);
        granted.StatusCode.Should().Be(HttpStatusCode.Created, await granted.Content.ReadAsStringAsync());
    }
}
