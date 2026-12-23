using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using GroundUp.Core.Abstractions;
using GroundUp.Data.Abstractions;
using GroundUp.Security;
using GroundUp.Security.Core.Dtos;
using GroundUp.Security.Core.Entities;
using GroundUp.Tests.Host.Data;
using GroundUp.Tests.Host.Documents;
using GroundUp.Tests.Integration.Auth;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace GroundUp.Tests.Integration.Security;

/// <summary>
/// The grants API (GU-40, Requirement 3 and 5) over the documents world: Ada, the team's built-in Admin, holds the
/// <c>security.grants.*</c> permissions; Dana does not. Immediate by default; Deferred through the team's setting.
/// </summary>
[Collection("AuthFlow")]
public sealed class AccessGrantsApiTests : SecuredDocumentsTestBase
{
    public AccessGrantsApiTests(AuthFlowTestFixture fixture) : base(fixture) { }

    [Fact]
    public async Task Grant_TheRolesHoldersSeeTheFolderAtOnce_AndRevoke_HidesItAgain()
    {
        var world = await SeedAsync();

        var granted = await GrantOverApiAsync(world, world.Ada, world.Folders["B"], world.ContractorId, world.ReaderPolicyId);
        granted.StatusCode.Should().Be(HttpStatusCode.Created, await granted.Content.ReadAsStringAsync());
        (await ListAsync(world, world.Carl, world.TeamId)).Items.Select(d => d.Title).Should().Contain("B");

        var grant = (await granted.Content.ReadFromJsonAsync<Envelope<AccessGrantDto>>())!.Data!;
        (await SendAsync(world, world.Ada, HttpMethod.Delete, $"/api/access-grants/{grant.Id}")).StatusCode.Should().Be(HttpStatusCode.OK);
        (await ListAsync(world, world.Carl, world.TeamId)).Items.Select(d => d.Title).Should().NotContain("B");
    }

    [Fact]
    public async Task List_ShowsAFoldersOwnAndInheritedGrants_AndNeedsThePermission()
    {
        var world = await SeedAsync();

        var response = await SendAsync(world, world.Ada, HttpMethod.Get, $"/api/access-grants?itemType={nameof(Folder)}&itemId={world.Folders["A1"]}");
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var grants = (await response.Content.ReadFromJsonAsync<Envelope<List<AccessGrantDto>>>())!.Data!;
        grants.Where(g => !g.Inherited).Should().HaveCount(2).And.OnlyContain(g => g.ItemId == world.Folders["A1"]);
        grants.Should().ContainSingle(g => g.Inherited && g.ItemId == world.Folders["A"] && g.RoleId == world.DeveloperId);

        (await SendAsync(world, world.Dana, HttpMethod.Get, $"/api/access-grants?itemType={nameof(Folder)}&itemId={world.Folders["A1"]}"))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Grant_WithoutThePermission_AnotherOrganizationsRole_TwiceOrOnAnUnknownFolder_IsRefused()
    {
        var world = await SeedAsync();

        (await GrantOverApiAsync(world, world.Dana, world.Folders["B"], world.ContractorId, world.ReaderPolicyId)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await GrantOverApiAsync(world, world.Ada, world.Folders["B"], world.OtherTenantRoleId, world.ReaderPolicyId)).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await GrantOverApiAsync(world, world.Ada, world.Folders["A2"], world.ContractorId, world.ReaderPolicyId)).StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await GrantOverApiAsync(world, world.Ada, Guid.NewGuid(), world.ContractorId, world.ReaderPolicyId)).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Deferred_AGrantWaits_UntilApply_ThenCounts()
    {
        var world = await SeedAsync();
        await SetTeamSettingAsync(world, "security.document.recompute", "Deferred");

        (await GrantOverApiAsync(world, world.Ada, world.Folders["B"], world.ContractorId, world.ReaderPolicyId)).StatusCode.Should().Be(HttpStatusCode.Created);
        (await ListAsync(world, world.Carl, world.TeamId)).Items.Select(d => d.Title).Should().NotContain("B");

        var pending = await SendAsync(world, world.Ada, HttpMethod.Get, $"/api/access-grants/pending?levelKey=team&scopeId={world.TeamId}");
        (await pending.Content.ReadFromJsonAsync<Envelope<List<PendingAccessChangeDto>>>())!.Data.Should().ContainSingle()
            .Which.Status.Should().Be(AccessRecomputeStatus.Pending);

        var dana = CreateBearerRequest(HttpMethod.Post, "/api/access-grants/apply", Token(world, world.Dana));
        dana.Content = JsonContent.Create(new { levelKey = "team", scopeId = world.TeamId });
        (await Client.SendAsync(dana)).StatusCode.Should().Be(HttpStatusCode.Forbidden);

        var apply = CreateBearerRequest(HttpMethod.Post, "/api/access-grants/apply", Token(world, world.Ada));
        apply.Content = JsonContent.Create(new { levelKey = "team", scopeId = world.TeamId });
        (await Client.SendAsync(apply)).StatusCode.Should().Be(HttpStatusCode.Accepted);

        // The test host has no outbox: the apply listener runs in the request
        (await ListAsync(world, world.Carl, world.TeamId)).Items.Select(d => d.Title).Should().Contain("B");
        var after = await SendAsync(world, world.Ada, HttpMethod.Get, $"/api/access-grants/pending?levelKey=team&scopeId={world.TeamId}");
        (await after.Content.ReadFromJsonAsync<Envelope<List<PendingAccessChangeDto>>>())!.Data.Should().BeEmpty();
    }

    [Fact]
    public async Task Mode_ATeamsSetting_ImpliedShowsAllButTheDenied_OffShowsEverything()
    {
        var world = await SeedAsync();

        await SetTeamSettingAsync(world, "security.document.mode", "Implied");
        (await ListAsync(world, world.Dana, world.TeamId)).Items.Select(d => d.Title).Should().BeEquivalentTo(["A", "A2", "B", "Loose"]);

        await SetTeamSettingAsync(world, "security.document.mode", "Off");
        (await ListAsync(world, world.Dana, world.TeamId)).Items.Should().HaveCount(5);
    }

    private Task<HttpResponseMessage> GrantOverApiAsync(World world, Guid userId, Guid folderId, Guid roleId, Guid policyId)
    {
        var request = CreateBearerRequest(HttpMethod.Post, "/api/access-grants", Token(world, userId));
        request.Content = JsonContent.Create(new GrantAccessRequest(nameof(Folder), folderId, roleId, policyId));
        return Client.SendAsync(request);
    }

    /// <summary>A setting at the team (the fixture runs no seeders, so the security settings are defined here).</summary>
    private async Task SetTeamSettingAsync(World world, string key, string value)
    {
        using var scope = Fixture.Services.CreateScope();
        await scope.ServiceProvider.GetServices<IDataSeeder>().OfType<SecuritySettingsSeeder>().Single().SeedAsync();
        // As Ada, the team's Admin: setting a value checks the caller's rights
        using var ada = GroundUp.Core.AmbientIdentity.Begin(world.Ada);
        var set = await scope.ServiceProvider.GetRequiredService<ISettingsService>()
            .SetAsync(key, value, world.TeamLevelId, world.TeamId);
        set.Success.Should().BeTrue(set.Message);
    }
}
