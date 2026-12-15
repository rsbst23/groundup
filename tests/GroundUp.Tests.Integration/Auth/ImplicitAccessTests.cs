using System.Net;
using FluentAssertions;
using GroundUp.Auth.Core;
using GroundUp.Auth.Core.Enums;
using GroundUp.Auth.Services;
using GroundUp.Core.Scopes;
using GroundUp.Tests.Host.Data;
using GroundUp.Tests.Host.Teams;
using GroundUp.Tests.Integration.Scopes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace GroundUp.Tests.Integration.Auth;

/// <summary>
/// GU-116 task 2: the worked example of the requirements on the host's teams. Organization Acme has
/// three teams: Alpha (private), Beta (members are Viewers), Gamma (members are Editors). Ann is
/// Tenant Admin; Bob and Cat are members of Acme; Dan is not. Bob is also Editor in Alpha; Cat holds a
/// role in Beta that denies reading.
/// </summary>
[Collection("AuthFlow")]
public sealed class ImplicitAccessTests : TeamAccessTestBase
{
    private const string Read = "gu116.items.read";
    private const string Write = "gu116.items.write";

    public ImplicitAccessTests(AuthFlowTestFixture fixture) : base(fixture)
    {
    }

    private sealed record Acme(
        Organization Org, Guid Alpha, Guid Beta, Guid Gamma, Guid Viewer, Guid Editor,
        Guid Bob, string BobToken, Guid Cat, string CatToken, Guid Dan, string DanToken);

    // ── What each person can do ───────────────────────────────────

    [Fact]
    public async Task WorkedExample_EachPersonsPermissions()
    {
        var acme = await SeedAcmeAsync();

        // Ann, Tenant Admin: everything everywhere
        foreach (var team in new[] { acme.Alpha, acme.Beta, acme.Gamma })
        {
            (await CanAsync(acme.Org.AdminId, Write, team)).Should().BeTrue();
        }

        // Bob: Editor in Alpha (explicit), Viewer in Beta and Editor in Gamma (as a member of Acme)
        (await CanAsync(acme.Bob, Write, acme.Alpha)).Should().BeTrue();
        (await CanAsync(acme.Bob, Read, acme.Beta)).Should().BeTrue();
        (await CanAsync(acme.Bob, Write, acme.Beta)).Should().BeFalse();
        (await CanAsync(acme.Bob, Write, acme.Gamma)).Should().BeTrue();

        // Cat: nothing in Alpha, her Deny wins over Beta's Viewer, Editor in Gamma
        (await CanAsync(acme.Cat, Read, acme.Alpha)).Should().BeFalse();
        (await CanAsync(acme.Cat, Read, acme.Beta)).Should().BeFalse("a Deny wins over the implicit role's Allow");
        (await CanAsync(acme.Cat, Write, acme.Gamma)).Should().BeTrue();

        // Dan, not in Acme: nothing
        foreach (var team in new[] { acme.Alpha, acme.Beta, acme.Gamma })
        {
            (await CanAsync(acme.Dan, Read, team)).Should().BeFalse();
        }
    }

    [Fact]
    public async Task WorkedExample_WhoMayEnterEachTeam()
    {
        var acme = await SeedAcmeAsync();

        (await CanEnterAsync(acme.BobToken, acme.Alpha)).Should().BeTrue("Bob is a member of Alpha");
        (await CanEnterAsync(acme.BobToken, acme.Beta)).Should().BeTrue();
        (await CanEnterAsync(acme.BobToken, acme.Gamma)).Should().BeTrue();
        (await CanEnterAsync(acme.CatToken, acme.Alpha)).Should().BeFalse("Alpha is private");
        (await CanEnterAsync(acme.CatToken, acme.Beta)).Should().BeTrue();
        (await CanEnterAsync(acme.DanToken, acme.Gamma)).Should().BeFalse();
        (await CanEnterAsync(acme.Org.AdminToken, acme.Alpha)).Should().BeTrue("Tenant Admins see private teams");
    }

    [Fact]
    public async Task ARoleWithoutPolicies_StillLetsTheMembersEnter()
    {
        var acme = await SeedAcmeAsync();
        var delta = await CreateTeamAsync(acme.Org);
        var empty = await SeedTeamRoleAsync(acme.Org, "Guest");
        await SetImplicitRoleAsync(acme.Org, delta, empty);

        (await CanEnterAsync(acme.BobToken, delta)).Should().BeTrue();
        (await CanAsync(acme.Bob, Read, delta)).Should().BeFalse();
    }

    // ── Listing the teams (GU-116 task 3) ─────────────────────────

    [Fact]
    public async Task WorkedExample_EachPersonsTeamList()
    {
        var acme = await SeedAcmeAsync();

        (await TeamNamesAsync(acme, acme.Org.AdminToken)).Should().Equal(Name(acme, "Alpha"), Name(acme, "Beta"), Name(acme, "Gamma"));
        (await TeamNamesAsync(acme, acme.BobToken)).Should().Equal(Name(acme, "Alpha"), Name(acme, "Beta"), Name(acme, "Gamma"));
        (await TeamNamesAsync(acme, acme.CatToken)).Should().Equal(Name(acme, "Beta"), Name(acme, "Gamma"));
    }

    [Fact]
    public async Task TeamList_SearchedAndPaged()
    {
        var acme = await SeedAcmeAsync();

        var searched = await SendAsync(
            HttpMethod.Get, $"/api/scopes/tenant/{acme.Org.TenantId}/children?level=team&searchTerm=gam", acme.CatToken);
        var paged = await SendAsync(
            HttpMethod.Get, $"/api/scopes/tenant/{acme.Org.TenantId}/children?level=team&pageSize=1&pageNumber=2", acme.CatToken);

        (await DataAsync(searched)).GetProperty("items").EnumerateArray().Select(i => i.GetProperty("name").GetString())
            .Should().Equal(Name(acme, "Gamma"));
        var page = await DataAsync(paged);
        page.GetProperty("totalRecords").GetInt32().Should().Be(2);
        page.GetProperty("items").EnumerateArray().Single().GetProperty("name").GetString().Should().Be(Name(acme, "Gamma"));
    }

    [Fact]
    public async Task MakingBetaPrivate_ItLeavesBobsListButStaysInCats()
    {
        var acme = await SeedAcmeAsync();

        await SetImplicitRoleAsync(acme.Org, acme.Beta, null);

        (await TeamNamesAsync(acme, acme.BobToken)).Should().Equal(Name(acme, "Alpha"), Name(acme, "Gamma"));
        (await TeamNamesAsync(acme, acme.CatToken)).Should().Equal(new[] { Name(acme, "Beta"), Name(acme, "Gamma") }, "Cat is a member of Beta");
    }

    [Fact]
    public async Task Search_FindsTheTeamsEachPersonMayOpen()
    {
        var acme = await SeedAcmeAsync();

        (await SearchAsync(acme.CatToken, Name(acme, "Alpha"))).Should().BeEmpty();
        (await SearchAsync(acme.CatToken, Name(acme, "Gamma"))).Should().Contain(acme.Gamma);
        (await SearchAsync(acme.BobToken, Name(acme, "Alpha"))).Should().Contain(acme.Alpha);
    }

    // ── Changes apply on the next check ───────────────────────────

    [Fact]
    public async Task MakingBetaPrivate_BobLosesItCatKeepsHerMembership()
    {
        var acme = await SeedAcmeAsync();
        (await CanAsync(acme.Bob, Read, acme.Beta)).Should().BeTrue();

        await SetImplicitRoleAsync(acme.Org, acme.Beta, null);

        (await CanAsync(acme.Bob, Read, acme.Beta)).Should().BeFalse();
        (await CanEnterAsync(acme.BobToken, acme.Beta)).Should().BeFalse();
        (await CanEnterAsync(acme.CatToken, acme.Beta)).Should().BeTrue("Cat has a membership in Beta");
    }

    [Fact]
    public async Task ChangingBetasRole_AppliesOnTheNextCheck()
    {
        var acme = await SeedAcmeAsync();
        (await CanAsync(acme.Bob, Write, acme.Beta)).Should().BeFalse();

        await SetImplicitRoleAsync(acme.Org, acme.Beta, acme.Editor);

        (await CanAsync(acme.Bob, Write, acme.Beta)).Should().BeTrue();
    }

    [Fact]
    public async Task RemovingBobFromAcme_HeLosesBetaAndGamma()
    {
        var acme = await SeedAcmeAsync();
        (await CanAsync(acme.Bob, Read, acme.Gamma)).Should().BeTrue();

        var removed = await SendAsync(HttpMethod.Delete, $"/api/members/{acme.Bob}", acme.Org.AdminToken);

        removed.StatusCode.Should().Be(HttpStatusCode.OK, await removed.Content.ReadAsStringAsync());
        (await CanAsync(acme.Bob, Read, acme.Beta)).Should().BeFalse();
        (await CanAsync(acme.Bob, Read, acme.Gamma)).Should().BeFalse();
    }

    // ── Implicit roles do not chain ───────────────────────────────

    [Fact]
    public async Task AParentsImplicitRole_DoesNotQualifyForTheChildsOne()
    {
        // Acme > West (child organization: Acme's members are Org Viewers there) > Ops (a team of West:
        // West's members are Viewers there). Eve is a member of Acme only; Fay is a member of West.
        var acme = await SeedAcmeAsync();
        var westId = await SeedChildOrganizationAsync(acme.Org);
        var orgViewer = await SeedRoleAsync(acme.Org.TenantId, $"Org Viewer {acme.Org.Suffix}");
        await SetImplicitRoleAtAsync(acme.Org, "tenant", westId, orgViewer);
        var ops = await SeedTeamRowAsync(westId);
        await SetImplicitRoleAsync(acme.Org, ops, acme.Viewer);
        var (eve, _) = await SeedOrganizationMemberAsync(acme.Org, "eve");
        var fay = await SeedUserAsync($"kc-fay-{Guid.NewGuid():N}", $"fay-{Guid.NewGuid():N}@example.com", "Fay");
        await SeedMembershipAsync(fay, westId);

        (await HoldsRoleAtAsync(eve, new ScopeRef(TestLevels.TenantId, westId), orgViewer)).Should().BeTrue("Eve is a member of West's parent");
        (await CanAsync(eve, Read, ops)).Should().BeFalse("her role in West is implicit, so it does not make her a member of West");
        (await CanAsync(fay, Read, ops)).Should().BeTrue();
    }

    // ── Grants and removals ───────────────────────────────────────

    [Fact]
    public async Task GrantToSomeoneWithOnlyTheImplicitRole_CreatesTheirMembership()
    {
        var acme = await SeedAcmeAsync();

        var response = await SendAsync(
            HttpMethod.Post, $"/api/members/{acme.Bob}/roles/{acme.Editor}?level=team&scope={acme.Beta}", acme.Org.AdminToken);

        response.StatusCode.Should().Be(HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        await using var auth = Fixture.CreateAuthDbContext();
        var tenantMembership = await auth.Memberships.SingleAsync(m => m.UserId == acme.Bob && m.ScopeId == acme.Org.TenantId);
        var membership = await auth.Memberships.SingleAsync(m => m.UserId == acme.Bob && m.ScopeId == acme.Beta);
        membership.Status.Should().Be(MembershipStatus.Active);
        membership.ParentMembershipId.Should().Be(tenantMembership.Id);
        (await CanAsync(acme.Bob, Write, acme.Beta)).Should().BeTrue();
    }

    [Fact]
    public async Task RemovingCatFromBeta_SheKeepsTheImplicitRole_AndAGrantReactivatesHerMembership()
    {
        var acme = await SeedAcmeAsync();
        Guid membershipId;
        await using (var before = Fixture.CreateAuthDbContext())
        {
            membershipId = (await before.Memberships.SingleAsync(m => m.UserId == acme.Cat && m.ScopeId == acme.Beta)).Id;
        }

        var removed = await SendInTeamAsync(HttpMethod.Delete, $"/api/members/{acme.Cat}", acme.Org.AdminToken, acme.Beta);

        removed.StatusCode.Should().Be(HttpStatusCode.OK, await removed.Content.ReadAsStringAsync());
        (await DataAsync(removed)).GetProperty("keepsImplicitRole").GetBoolean().Should().BeTrue();
        (await CanAsync(acme.Cat, Read, acme.Beta)).Should().BeTrue("her Deny went with her membership; Beta's Viewer stays");

        var granted = await SendAsync(
            HttpMethod.Post, $"/api/members/{acme.Cat}/roles/{acme.Editor}?level=team&scope={acme.Beta}", acme.Org.AdminToken);

        granted.StatusCode.Should().Be(HttpStatusCode.Created, await granted.Content.ReadAsStringAsync());
        await using var after = Fixture.CreateAuthDbContext();
        var memberships = await after.Memberships.Where(m => m.UserId == acme.Cat && m.ScopeId == acme.Beta).ToListAsync();
        memberships.Should().ContainSingle().Which.Id.Should().Be(membershipId);
        memberships[0].Status.Should().Be(MembershipStatus.Active);
    }

    [Fact]
    public async Task RemovingBobFromAlpha_PrivateSoHeKeepsNothing()
    {
        var acme = await SeedAcmeAsync();

        var removed = await SendInTeamAsync(HttpMethod.Delete, $"/api/members/{acme.Bob}", acme.Org.AdminToken, acme.Alpha);

        removed.StatusCode.Should().Be(HttpStatusCode.OK, await removed.Content.ReadAsStringAsync());
        (await DataAsync(removed)).GetProperty("keepsImplicitRole").GetBoolean().Should().BeFalse();
        (await CanEnterAsync(acme.BobToken, acme.Alpha)).Should().BeFalse();
    }

    [Fact]
    public async Task GrantToSomeoneOutsideTheOrganization_NotAMember()
    {
        var acme = await SeedAcmeAsync();

        var response = await SendAsync(
            HttpMethod.Post, $"/api/members/{acme.Dan}/roles/{acme.Editor}?level=team&scope={acme.Gamma}", acme.Org.AdminToken);

        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await ErrorCodeAsync(response)).Should().Be(AuthErrorCodes.NotAMember);
    }

    // ── The explanation ───────────────────────────────────────────

    [Fact]
    public async Task BobsExplanationInBeta_NamesTheExplicitAndTheImplicitSource()
    {
        var acme = await SeedAcmeAsync();
        string orgName;
        await using (var auth = Fixture.CreateAuthDbContext())
        {
            orgName = (await auth.Tenants.SingleAsync(t => t.Id == acme.Org.TenantId)).Name;
        }

        // Editor in Beta makes Bob a member there, so his explanation can be read; Viewer stays implicit
        var granted = await SendAsync(
            HttpMethod.Post, $"/api/members/{acme.Bob}/roles/{acme.Editor}?level=team&scope={acme.Beta}", acme.Org.AdminToken);
        granted.StatusCode.Should().Be(HttpStatusCode.Created, await granted.Content.ReadAsStringAsync());

        var response = await SendAsync(
            HttpMethod.Get, $"/api/members/{acme.Bob}/permissions?level=team&scope={acme.Beta}&searchTerm={Read}", acme.Org.AdminToken);

        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        var row = (await DataAsync(response)).GetProperty("items").EnumerateArray().Single(i => i.GetProperty("key").GetString() == Read);
        var sources = row.GetProperty("sources").EnumerateArray().ToList();
        var fromMembers = sources.Single(s => s.GetProperty("implicitFromScopeId").ValueKind != System.Text.Json.JsonValueKind.Null);
        fromMembers.GetProperty("implicitFromScopeId").GetGuid().Should().Be(acme.Org.TenantId);
        fromMembers.GetProperty("implicitFromName").GetString().Should().Be(orgName);
        fromMembers.GetProperty("roleName").GetString().Should().Be("Viewer");
        sources.Should().Contain(s => s.GetProperty("roleName").GetString() == "Editor"
            && s.GetProperty("implicitFromScopeId").ValueKind == System.Text.Json.JsonValueKind.Null);
    }

    // ── Setup ─────────────────────────────────────────────────────

    // ── What /auth/me says (walkthrough fix 2) ───────────────────

    [Fact]
    public async Task Me_InATeam_TheImplicitRoleTheUserHoldsThere_WithItsParent()
    {
        var acme = await SeedAcmeAsync();

        var beta = await MeScopeAsync(acme.BobToken, acme.Beta);
        var gamma = await MeScopeAsync(acme.BobToken, acme.Gamma);
        var alpha = await MeScopeAsync(acme.BobToken, acme.Alpha);

        var viewer = beta.GetProperty("implicitRole");
        viewer.GetProperty("roleId").GetGuid().Should().Be(acme.Viewer);
        viewer.GetProperty("parentLevelKey").GetString().Should().Be(ScopeLevelKeys.Tenant);
        viewer.GetProperty("parentScopeId").GetGuid().Should().Be(acme.Org.TenantId);
        viewer.GetProperty("parentName").GetString().Should().NotBeNullOrEmpty();
        gamma.GetProperty("implicitRole").GetProperty("roleId").GetGuid().Should().Be(acme.Editor);
        alpha.GetProperty("implicitRole").ValueKind.Should().Be(System.Text.Json.JsonValueKind.Null, "Alpha is private");
    }

    [Fact]
    public async Task Me_AtTheOrganization_NoImplicitRole()
    {
        var acme = await SeedAcmeAsync();

        var response = await SendAsync(HttpMethod.Get, "/auth/me", acme.BobToken);
        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());

        var scope = (await BodyAsync(response)).GetProperty("scope");
        scope.GetProperty("scopeId").GetGuid().Should().Be(acme.Org.TenantId);
        scope.GetProperty("implicitRole").ValueKind.Should().Be(System.Text.Json.JsonValueKind.Null);
    }

    /// <summary><c>/auth/me</c> in the team's scope: its <c>scope</c> object.</summary>
    private async Task<System.Text.Json.JsonElement> MeScopeAsync(string token, Guid teamId)
    {
        var response = await SendInTeamAsync(HttpMethod.Get, "/auth/me", token, teamId);
        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        var scope = (await BodyAsync(response)).GetProperty("scope");
        scope.GetProperty("scopeId").GetGuid().Should().Be(teamId);
        return scope;
    }

    private async Task<Acme> SeedAcmeAsync()
    {
        var org = await SeedOrganizationAsync();
        var alpha = await CreateTeamAsync(org, $"Alpha {org.Suffix}");
        var beta = await CreateTeamAsync(org, $"Beta {org.Suffix}");
        var gamma = await CreateTeamAsync(org, $"Gamma {org.Suffix}");
        var viewer = await SeedTeamRoleAsync(org, "Viewer", Read);
        var editor = await SeedTeamRoleAsync(org, "Editor", Read, Write);
        var noRead = await SeedTeamRoleAsync(org, "No Read", [], [Read]);
        await SetImplicitRoleAsync(org, beta, viewer);
        await SetImplicitRoleAsync(org, gamma, editor);

        await SeedTeamMembershipAsync(org.MemberId, org.TenantId, alpha);
        await SeedTeamAssignmentAsync(org.MemberId, editor, alpha);

        var (cat, catToken) = await SeedOrganizationMemberAsync(org, "cat");
        await SeedTeamMembershipAsync(cat, org.TenantId, beta);
        await SeedTeamAssignmentAsync(cat, noRead, beta);

        var other = await SeedOrganizationAsync();
        return new Acme(org, alpha, beta, gamma, viewer, editor, org.MemberId, org.MemberToken, cat, catToken, other.MemberId, other.MemberToken);
    }

    private static string Name(Acme acme, string team) => $"{team} {acme.Org.Suffix}";

    /// <summary>The names in the caller's list of Acme's teams, as the scope picker loads it.</summary>
    private async Task<List<string?>> TeamNamesAsync(Acme acme, string token)
    {
        var response = await SendAsync(HttpMethod.Get, $"/api/scopes/tenant/{acme.Org.TenantId}/children?level=team", token);
        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return (await DataAsync(response)).GetProperty("items").EnumerateArray().Select(i => i.GetProperty("name").GetString()).ToList();
    }

    /// <summary>The scope ids in the picker's search results for <paramref name="term"/>.</summary>
    private async Task<List<Guid>> SearchAsync(string token, string term)
    {
        var response = await SendAsync(HttpMethod.Get, $"/api/scopes/tree/search?q={Uri.EscapeDataString(term)}", token);
        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return (await DataAsync(response)).EnumerateArray().Select(n => n.GetProperty("scopeId").GetGuid()).ToList();
    }

    private async Task SetImplicitRoleAtAsync(Organization org, string levelKey, Guid scopeId, Guid roleId)
    {
        var response = await SendAsync(HttpMethod.Put, $"/api/scopes/{levelKey}/{scopeId}/implicit-role", org.AdminToken, new { roleId });
        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
    }

    /// <summary>A team of the organization saved directly (no creator membership), as for a child organization.</summary>
    private async Task<Guid> SeedTeamRowAsync(Guid tenantId)
    {
        await using var host = new HostDbContext(new DbContextOptionsBuilder<HostDbContext>().UseNpgsql(Fixture.ConnectionString).Options);
        var team = new Team { Name = $"Ops {Guid.NewGuid():N}", TenantId = tenantId };
        host.Teams.Add(team);
        await host.SaveChangesAsync();
        return team.Id;
    }

    private async Task<bool> HoldsRoleAtAsync(Guid userId, ScopeRef scope, Guid roleId)
    {
        using var serviceScope = Fixture.Services.CreateScope();
        var report = await serviceScope.ServiceProvider.GetRequiredService<IPermissionService>().GetEffectivePermissionsAsync(userId, scope);
        return report.Permissions.Grants.Any(g => g.RoleId == roleId);
    }
}
