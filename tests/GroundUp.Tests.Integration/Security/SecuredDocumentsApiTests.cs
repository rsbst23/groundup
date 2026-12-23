using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using GroundUp.Auth.Core.Entities;
using GroundUp.Auth.Core.Enums;
using GroundUp.Core.Abstractions;
using GroundUp.Core.Scopes;
using GroundUp.Security.Core;
using GroundUp.Security.Core.Entities;
using GroundUp.Tests.Host.Data;
using GroundUp.Tests.Host.Documents;
using GroundUp.Tests.Host.Permissions;
using GroundUp.Tests.Host.Teams;
using GroundUp.Tests.Integration.Auth;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace GroundUp.Tests.Integration.Security;

/// <summary>Object-level security through the test host's documents API (GU-40, Explicit mode); the world is <see cref="SecuredDocumentsTestBase"/>'s.</summary>
[Collection("AuthFlow")]
public sealed class SecuredDocumentsApiTests : SecuredDocumentsTestBase
{
    public SecuredDocumentsApiTests(AuthFlowTestFixture fixture) : base(fixture) { }

    [Fact]
    public async Task List_ADeveloper_SeesTheirFolderAndBelow_NotTheDeniedOne_NorAnotherRolesFolder()
    {
        var world = await SeedAsync();

        var page = await ListAsync(world, world.Dana, world.TeamId);

        page.Items.Select(d => d.Title).Should().BeEquivalentTo(["A", "A2", "Loose"]);
        page.TotalRecords.Should().Be(3);
    }

    [Fact]
    public async Task List_SomeoneWithTwoRoles_SeesBothRolesFolders_AndADenyOfOneRoleWins()
    {
        var world = await SeedAsync();

        var page = await ListAsync(world, world.Sam, world.TeamId);

        // A1: Security allows it, Developer denies it
        page.Items.Select(d => d.Title).Should().BeEquivalentTo(["A", "A2", "B", "Loose"]);
    }

    [Fact]
    public async Task List_WithoutTheFeature_IsEmpty_AndTheBuiltInAdmin_SeesOnlyTheUnrestricted()
    {
        var world = await SeedAsync();

        (await ListAsync(world, world.Olive, world.TeamId)).Items.Should().BeEmpty();
        (await ListAsync(world, world.Ada, world.TeamId)).Items.Select(d => d.Title).Should().Equal("Loose");
    }

    [Fact]
    public async Task List_AcrossTeams_LeavesOutTheTeamTheyAreNotIn()
    {
        var world = await SeedAsync();

        var page = await ListAsync(world, world.Dana, teamId: null);

        page.Items.Select(d => d.Title).Should().BeEquivalentTo(["A", "A2", "Loose"]);
    }

    [Fact]
    public async Task GetById_ADocumentTheyMayNotRead_IsNotFound()
    {
        var world = await SeedAsync();

        (await SendAsync(world, world.Dana, HttpMethod.Get, $"/api/documents/{world.Docs["A"]}")).StatusCode.Should().Be(HttpStatusCode.OK);
        (await SendAsync(world, world.Dana, HttpMethod.Get, $"/api/documents/{world.Docs["B"]}")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await SendAsync(world, world.Dana, HttpMethod.Get, $"/api/documents/{world.Docs["A1"]}")).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Update_ReadOnly_IsForbidden_Unreadable_IsNotFound_Allowed_Saves()
    {
        var world = await SeedAsync();

        (await UpdateAsync(world, world.Carl, "A2", world.Folders["A2"], "Changed")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await UpdateAsync(world, world.Carl, "B", world.Folders["B"], "Changed")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await UpdateAsync(world, world.Dana, "A", world.Folders["A"], "Changed")).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Update_AMove_NeedsTheUpdateOnTheNewFolder_AndAFolderOfTheSameTeam()
    {
        var world = await SeedAsync();

        (await UpdateAsync(world, world.Dana, "A", world.Folders["B"], "A")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await UpdateAsync(world, world.Dana, "A", world.OtherTeamFolder, "A")).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await UpdateAsync(world, world.Sam, "A", world.Folders["B"], "A")).StatusCode.Should().Be(HttpStatusCode.OK);

        (await ListAsync(world, world.Dana, world.TeamId)).Items.Select(d => d.Title).Should().NotContain("A");
    }

    [Fact]
    public async Task Create_IntoAFolder_NeedsTheCreateThere_AndDelete_NeedsTheDelete()
    {
        var world = await SeedAsync();

        (await CreateAsync(world, world.Dana, world.Folders["A"], "New in A")).StatusCode.Should().Be(HttpStatusCode.Created);
        (await CreateAsync(world, world.Dana, world.Folders["B"], "New in B")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await SendAsync(world, world.Dana, HttpMethod.Delete, $"/api/documents/{world.Docs["A"]}")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Allowed_ASetBasedCheck_KeepsTheDocumentsTheyMayUpdate()
    {
        var world = await SeedAsync();
        var request = CreateBearerRequest(HttpMethod.Post, "/api/documents/allowed", Token(world, world.Dana));
        request.Content = JsonContent.Create(new { permission = TestHostPermissions.DocumentsUpdate, ids = new[] { world.Docs["A"], world.Docs["A2"], world.Docs["B"], world.Docs["A1"] } });

        var response = await Client.SendAsync(request);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await response.Content.ReadFromJsonAsync<Envelope<List<Guid>>>())!.Data.Should().BeEquivalentTo([world.Docs["A"], world.Docs["A2"]]);
    }

    [Fact]
    public async Task FolderChanges_AMoveANewFolderAndADelete_KeepTheGrantsInStep()
    {
        var world = await SeedAsync();

        // B moves under A: Dana now sees it through A
        await WithHostContextAsync(async db =>
        {
            (await db.Folders.SingleAsync(f => f.Id == world.Folders["B"])).ParentId = world.Folders["A"];
            await db.SaveChangesAsync();
        });
        (await ListAsync(world, world.Dana, world.TeamId)).Items.Select(d => d.Title).Should().Contain("B");

        // A new folder under A counts at once
        var a3 = Guid.Empty;
        await WithHostContextAsync(async db =>
        {
            var folder = new Folder { TenantId = world.TenantId, TeamId = world.TeamId, ParentId = world.Folders["A"], Name = "A3" };
            db.Folders.Add(folder);
            await db.SaveChangesAsync();
            a3 = folder.Id;
            db.Documents.Add(new Document { TenantId = world.TenantId, TeamId = world.TeamId, FolderId = a3, Title = "A3" });
            await db.SaveChangesAsync();
        });
        (await ListAsync(world, world.Dana, world.TeamId)).Items.Select(d => d.Title).Should().Contain("A3");

        // A under its own child is refused; deleting A2 removes its grants
        await WithHostContextAsync(async db =>
        {
            (await db.Folders.SingleAsync(f => f.Id == world.Folders["A"])).ParentId = world.Folders["A1"];
            await db.Invoking(d => d.SaveChangesAsync()).Should().ThrowAsync<InvalidOperationException>();
        });
        await WithHostContextAsync(async db =>
        {
            db.Folders.Remove(await db.Folders.SingleAsync(f => f.Id == world.Folders["A2"]));
            await db.SaveChangesAsync();
            (await db.Set<AccessGrant>().CountAsync(g => g.ItemId == world.Folders["A2"])).Should().Be(0);
            (await db.Set<EffectiveGrant>().CountAsync(g => g.ItemId == world.Folders["A2"])).Should().Be(0);
        });
    }
}
