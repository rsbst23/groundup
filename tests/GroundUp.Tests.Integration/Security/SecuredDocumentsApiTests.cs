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

/// <summary>
/// Object-level security through the test host's documents API (GU-40, Explicit mode): a team with folders A (A1, A2
/// below it) and B, a document in each and one in no folder, and a second team. Developer has Worker on A and No read on
/// A1; Security has Worker on B and on A1; Contractor has Reader on A2. Dana is a Developer, Sam a Developer and a
/// Security member, Carl a Contractor, Olive holds a role with no document permissions, Ada is the team's built-in Admin.
/// </summary>
[Collection("AuthFlow")]
public sealed class SecuredDocumentsApiTests : AuthFlowTestBase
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

    // ---- The world ----

    private sealed record World(
        Guid TenantId, Guid TeamId, Guid Dana, Guid Sam, Guid Carl, Guid Olive, Guid Ada,
        Dictionary<string, Guid> Folders, Dictionary<string, Guid> Docs, Guid OtherTeamFolder);

    private sealed record Envelope<T>(T? Data, bool Success, int StatusCode);

    private sealed record Page(List<DocumentDto> Items, int TotalRecords);

    private async Task<World> SeedAsync()
    {
        var tenantId = await SeedTenantAsync("Secured", $"secured-{Guid.NewGuid():N}");
        Guid teamLevel, tenantLevel;
        using (var scope = Fixture.Services.CreateScope())
        {
            var levels = scope.ServiceProvider.GetRequiredService<IScopeLevelRegistry>();
            teamLevel = (await levels.GetAsync(TeamScopeHierarchy.Key))!.Id;
            tenantLevel = (await levels.GetAsync(ScopeLevelKeys.Tenant))!.Id;
        }

        var folders = new Dictionary<string, Guid>();
        var docs = new Dictionary<string, Guid>();
        Guid teamId = Guid.Empty, otherTeamFolder = Guid.Empty;
        await WithHostContextAsync(async db =>
        {
            var team = new Team { TenantId = tenantId, Name = "Team" };
            var other = new Team { TenantId = tenantId, Name = "Other team" };
            db.Teams.AddRange(team, other);
            await db.SaveChangesAsync();
            teamId = team.Id;
            Folder Add(string name, Guid team, Guid? parent)
            {
                var folder = new Folder { TenantId = tenantId, TeamId = team, ParentId = parent, Name = name };
                db.Folders.Add(folder);
                return folder;
            }

            var a = Add("A", team.Id, null);
            var b = Add("B", team.Id, null);
            var c = Add("C", other.Id, null);
            await db.SaveChangesAsync();
            var a1 = Add("A1", team.Id, a.Id);
            var a2 = Add("A2", team.Id, a.Id);
            await db.SaveChangesAsync();
            foreach (var f in new[] { a, a1, a2, b })
            {
                folders[f.Name] = f.Id;
            }

            otherTeamFolder = c.Id;
            var documents = folders.Select(f => new Document { TenantId = tenantId, TeamId = team.Id, FolderId = f.Value, Title = f.Key })
                .Append(new Document { TenantId = tenantId, TeamId = team.Id, Title = "Loose" })
                .Append(new Document { TenantId = tenantId, TeamId = other.Id, FolderId = c.Id, Title = "C" })
                .ToList();
            db.Documents.AddRange(documents);
            await db.SaveChangesAsync();
            foreach (var d in documents.Where(d => d.TeamId == team.Id))
            {
                docs[d.Title] = d.Id;
            }
        });

        var keys = new Dictionary<string, Guid>();
        foreach (var key in new[] { TestHostPermissions.DocumentsRead, TestHostPermissions.DocumentsCreate, TestHostPermissions.DocumentsUpdate, TestHostPermissions.DocumentsDelete })
        {
            keys[key] = await EnsurePermissionAsync(key);
        }

        await using var auth = Fixture.CreateAuthDbContext();
        Policy PolicyOf(string name, PermissionEffect effect, params string[] permissionKeys)
        {
            var policy = new Policy { Name = $"{name} {Guid.NewGuid():N}", OwnerLevelId = tenantLevel, OwnerScopeId = tenantId };
            auth.Policies.Add(policy);
            foreach (var key in permissionKeys)
            {
                auth.PolicyPermissions.Add(new PolicyPermission { PolicyId = policy.Id, Policy = policy, PermissionId = keys[key], Effect = effect });
            }

            return policy;
        }

        var feature = PolicyOf("Feature", PermissionEffect.Allow, TestHostPermissions.DocumentsRead, TestHostPermissions.DocumentsCreate,
            TestHostPermissions.DocumentsUpdate, TestHostPermissions.DocumentsDelete);
        var worker = PolicyOf("Worker", PermissionEffect.Allow, TestHostPermissions.DocumentsRead, TestHostPermissions.DocumentsCreate, TestHostPermissions.DocumentsUpdate);
        var reader = PolicyOf("Reader", PermissionEffect.Allow, TestHostPermissions.DocumentsRead);
        var noRead = PolicyOf("No read", PermissionEffect.Deny, TestHostPermissions.DocumentsRead);
        Role RoleOf(string name, Policy? policy)
        {
            var role = new Role
            {
                Name = $"{name} {Guid.NewGuid():N}",
                RoleType = RoleType.Application,
                OwnerLevelId = tenantLevel,
                OwnerScopeId = tenantId,
                AssignableLevelId = teamLevel,
            };
            auth.Roles.Add(role);
            if (policy is not null)
            {
                auth.RolePolicies.Add(new RolePolicy { RoleId = role.Id, Role = role, PolicyId = policy.Id, Policy = policy });
            }

            return role;
        }

        var developer = RoleOf("Developer", feature);
        var security = RoleOf("Security", feature);
        var contractor = RoleOf("Contractor", feature);
        var outsider = RoleOf("Outsider", null);
        await auth.SaveChangesAsync();
        var teamAdmin = await auth.Roles.Where(r => r.IsBuiltIn && r.AssignableLevelId == teamLevel).Select(r => r.Id).SingleAsync();

        async Task<Guid> PersonAsync(string name, params Guid[] roles)
        {
            var user = await SeedUserAsync($"ext-{Guid.NewGuid():N}", $"{name}-{Guid.NewGuid():N}@test.com", name);
            var tenantMembership = await SeedMembershipAsync(user, tenantId);
            auth.Memberships.Add(new Membership
            {
                UserId = user, LevelId = teamLevel, ScopeId = teamId, ParentMembershipId = tenantMembership, Status = MembershipStatus.Active,
            });
            foreach (var role in roles)
            {
                auth.UserRoles.Add(new UserRole { UserId = user, RoleId = role, LevelId = teamLevel, ScopeId = teamId });
            }

            await auth.SaveChangesAsync();
            return user;
        }

        var dana = await PersonAsync("Dana", developer.Id);
        var sam = await PersonAsync("Sam", developer.Id, security.Id);
        var carl = await PersonAsync("Carl", contractor.Id);
        var olive = await PersonAsync("Olive", outsider.Id);
        var ada = await PersonAsync("Ada", teamAdmin);

        await GrantAsync(tenantId, teamId, folders["A"], developer.Id, worker.Id);
        await GrantAsync(tenantId, teamId, folders["A1"], developer.Id, noRead.Id);
        await GrantAsync(tenantId, teamId, folders["B"], security.Id, worker.Id);
        await GrantAsync(tenantId, teamId, folders["A1"], security.Id, worker.Id);
        await GrantAsync(tenantId, teamId, folders["A2"], contractor.Id, reader.Id);
        return new World(tenantId, teamId, dana, sam, carl, olive, ada, folders, docs, otherTeamFolder);
    }

    /// <summary>The permission, created when the catalog does not have it yet (another test class may create it at the same time).</summary>
    private async Task<Guid> EnsurePermissionAsync(string key)
    {
        await using var context = Fixture.CreateAuthDbContext();
        var existing = await context.Permissions.AsNoTracking().FirstOrDefaultAsync(p => p.Key == key);
        if (existing is not null)
        {
            return existing.Id;
        }

        var permission = new Permission { Key = key, Name = key, Module = key.Split('.')[0] };
        context.Permissions.Add(permission);
        try
        {
            await context.SaveChangesAsync();
            return permission.Id;
        }
        catch (DbUpdateException)
        {
            await using var again = Fixture.CreateAuthDbContext();
            return (await again.Permissions.AsNoTracking().SingleAsync(p => p.Key == key)).Id;
        }
    }

    private async Task GrantAsync(Guid tenantId, Guid teamId, Guid folderId, Guid roleId, Guid policyId)
    {
        using var scope = Fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<HostDbContext>();
        db.Set<AccessGrant>().Add(new AccessGrant
        {
            TenantId = tenantId, ScopeId = teamId, ItemType = nameof(Folder), ItemId = folderId, RoleId = roleId, PolicyId = policyId,
        });
        await db.SaveChangesAsync();
        await scope.ServiceProvider.GetRequiredService<IAccessRecompute>().RecomputeAsync(teamId, nameof(Folder), [folderId]);
    }

    private async Task WithHostContextAsync(Func<HostDbContext, Task> work)
    {
        using var scope = Fixture.Services.CreateScope();
        await work(scope.ServiceProvider.GetRequiredService<HostDbContext>());
    }

    // ---- Requests ----

    private string Token(World world, Guid userId) => Fixture.GenerateTestToken(userId, world.TenantId);

    private Task<HttpResponseMessage> SendAsync(World world, Guid userId, HttpMethod method, string url) =>
        Client.SendAsync(CreateBearerRequest(method, url, Token(world, userId)));

    private async Task<Page> ListAsync(World world, Guid userId, Guid? teamId)
    {
        var response = await SendAsync(world, userId, HttpMethod.Get, teamId is Guid t ? $"/api/documents?teamId={t}&pageSize=50" : "/api/documents?pageSize=50");
        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<Envelope<Page>>())!.Data!;
    }

    private Task<HttpResponseMessage> UpdateAsync(World world, Guid userId, string title, Guid folderId, string newTitle)
    {
        var request = CreateBearerRequest(HttpMethod.Put, $"/api/documents/{world.Docs[title]}", Token(world, userId));
        request.Content = JsonContent.Create(new DocumentDto { Id = world.Docs[title], TeamId = world.TeamId, FolderId = folderId, Title = newTitle });
        return Client.SendAsync(request);
    }

    private Task<HttpResponseMessage> CreateAsync(World world, Guid userId, Guid folderId, string title)
    {
        var request = CreateBearerRequest(HttpMethod.Post, "/api/documents", Token(world, userId));
        request.Content = JsonContent.Create(new DocumentDto { TeamId = world.TeamId, FolderId = folderId, Title = title });
        return Client.SendAsync(request);
    }
}
