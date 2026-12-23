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
/// The world of the documents tests (GU-40, Explicit mode): a team with folders A (A1, A2 below it) and B, a document in
/// each and one in no folder, and a second team. Developer has Worker on A and No read on A1; Security has Worker on B
/// and on A1; Contractor has Reader on A2. Dana is a Developer, Sam a Developer and a Security member, Carl a
/// Contractor, Olive holds a role with no document permissions, Ada is the team's built-in Admin.
/// </summary>
public abstract class SecuredDocumentsTestBase : AuthFlowTestBase
{
    protected SecuredDocumentsTestBase(AuthFlowTestFixture fixture) : base(fixture) { }
    // ---- The world ----

    protected sealed record World(
        Guid TenantId, Guid TeamId, Guid Dana, Guid Sam, Guid Carl, Guid Olive, Guid Ada,
        Dictionary<string, Guid> Folders, Dictionary<string, Guid> Docs, Guid OtherTeamFolder, Guid TeamLevelId,
        Guid DeveloperId, Guid ContractorId, Guid ReaderPolicyId, Guid OtherTenantRoleId);

    protected sealed record Envelope<T>(T? Data, bool Success, int StatusCode);

    protected sealed record Page(List<DocumentDto> Items, int TotalRecords);

    protected async Task<World> SeedAsync()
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
        // A role of another organization, which may not be granted here
        var elsewhere = await SeedTenantAsync("Elsewhere", $"elsewhere-{Guid.NewGuid():N}");
        var foreign = new Role
        {
            Name = $"Foreign {Guid.NewGuid():N}", RoleType = RoleType.Application, OwnerLevelId = tenantLevel, OwnerScopeId = elsewhere, AssignableLevelId = teamLevel,
        };
        auth.Roles.Add(foreign);
        await auth.SaveChangesAsync();
        return new World(tenantId, teamId, dana, sam, carl, olive, ada, folders, docs, otherTeamFolder, teamLevel,
            developer.Id, contractor.Id, reader.Id, foreign.Id);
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

    protected async Task GrantAsync(Guid tenantId, Guid teamId, Guid folderId, Guid roleId, Guid policyId)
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

    protected async Task WithHostContextAsync(Func<HostDbContext, Task> work)
    {
        using var scope = Fixture.Services.CreateScope();
        await work(scope.ServiceProvider.GetRequiredService<HostDbContext>());
    }

    // ---- Requests ----

    protected string Token(World world, Guid userId) => Fixture.GenerateTestToken(userId, world.TenantId);

    protected Task<HttpResponseMessage> SendAsync(World world, Guid userId, HttpMethod method, string url) =>
        Client.SendAsync(CreateBearerRequest(method, url, Token(world, userId)));

    protected async Task<Page> ListAsync(World world, Guid userId, Guid? teamId)
    {
        var response = await SendAsync(world, userId, HttpMethod.Get, teamId is Guid t ? $"/api/documents?teamId={t}&pageSize=50" : "/api/documents?pageSize=50");
        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<Envelope<Page>>())!.Data!;
    }

    protected Task<HttpResponseMessage> UpdateAsync(World world, Guid userId, string title, Guid folderId, string newTitle)
    {
        var request = CreateBearerRequest(HttpMethod.Put, $"/api/documents/{world.Docs[title]}", Token(world, userId));
        request.Content = JsonContent.Create(new DocumentDto { Id = world.Docs[title], TeamId = world.TeamId, FolderId = folderId, Title = newTitle });
        return Client.SendAsync(request);
    }

    protected Task<HttpResponseMessage> CreateAsync(World world, Guid userId, Guid folderId, string title)
    {
        var request = CreateBearerRequest(HttpMethod.Post, "/api/documents", Token(world, userId));
        request.Content = JsonContent.Create(new DocumentDto { TeamId = world.TeamId, FolderId = folderId, Title = title });
        return Client.SendAsync(request);
    }
}
