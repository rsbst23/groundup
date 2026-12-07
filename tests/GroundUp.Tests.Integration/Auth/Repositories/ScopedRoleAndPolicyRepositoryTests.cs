using FluentAssertions;
using GroundUp.Auth.Core;
using GroundUp.Auth.Core.Entities;
using GroundUp.Auth.Core.Enums;
using GroundUp.Core.Models;
using GroundUp.Core.Scopes;
using static GroundUp.Tests.Integration.Auth.Repositories.ScopedRepositoriesFixture;

namespace GroundUp.Tests.Integration.Auth.Repositories;

/// <summary>
/// Roles and policies listed at a scope (GU-105 task 6.1): owned on the chain, with the owner and
/// <c>isInherited</c>; roles assignable only above the scope are left out; usage counts at every scope (G8).
/// </summary>
[Collection("ScopedRepositories")]
public sealed class ScopedRoleAndPolicyRepositoryTests
{
    private readonly ScopedRepositoriesFixture _db;

    public ScopedRoleAndPolicyRepositoryTests(ScopedRepositoriesFixture db)
    {
        _db = db;
    }

    private static FilterParams All => new() { PageSize = 100 };

    [Fact]
    public async Task ListAtAsync_ChildTenant_OwnAndParentRolesAndTheBuiltInsBelowSystem_NotASiblingsOrTheSuperAdmin()
    {
        var (acme, west, east) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        await _db.AddAsync(
            RoleAt(TenantScope(acme), "Acme Viewer"),
            RoleAt(TenantScope(west), "West Editor"),
            RoleAt(TenantScope(east), "East Editor"));
        var chain = TenantChain((west, "Acme West"), (acme, "Acme"));
        await using var context = _db.CreateContext();

        var page = (await _db.Roles(context).ListAtAsync(chain, All)).Data!;

        page.Items.Select(r => r.Name).Should().BeEquivalentTo(
            ["Acme Viewer", "West Editor", AuthRoleNames.TenantAdmin, "Workspace Admin"]);
        var own = page.Items.Single(r => r.Name == "West Editor");
        own.IsInherited.Should().BeFalse();
        own.OwnerLevelKey.Should().Be(ScopeLevelKeys.Tenant);
        own.OwnerName.Should().Be("Acme West");
        own.AssignableLevelKey.Should().Be(ScopeLevelKeys.Tenant);
        var fromParent = page.Items.Single(r => r.Name == "Acme Viewer");
        fromParent.IsInherited.Should().BeTrue();
        fromParent.OwnerScopeId.Should().Be(acme);
        fromParent.OwnerName.Should().Be("Acme");
        var builtIn = page.Items.Single(r => r.Name == AuthRoleNames.TenantAdmin);
        builtIn.IsInherited.Should().BeTrue();
        builtIn.IsBuiltIn.Should().BeTrue();
        builtIn.OwnerLevelKey.Should().Be(ScopeLevelKeys.System);
    }

    [Fact]
    public async Task ListAtAsync_Workspace_RolesAssignableThere_NotTenantRoles()
    {
        var (acme, ws) = (Guid.NewGuid(), Guid.NewGuid());
        await _db.AddAsync(
            RoleAt(TenantScope(acme), "Acme Member"),
            RoleAt(TenantScope(acme), "Case Reviewer", ScopedRepositoriesFixture.Workspace.Id),
            RoleAt(WorkspaceScope(ws), "Case Clerk"));
        await using var context = _db.CreateContext();

        var page = (await _db.Roles(context).ListAtAsync(WorkspaceChain(ws, "Case 1", (acme, "Acme")), All)).Data!;

        page.Items.Select(r => r.Name).Should().BeEquivalentTo(["Case Reviewer", "Case Clerk", "Workspace Admin"]);
        page.Items.Single(r => r.Name == "Case Reviewer").Should().Match<GroundUp.Auth.Core.Dtos.ScopedRoleDto>(r =>
            r.IsInherited && r.OwnerLevelKey == ScopeLevelKeys.Tenant && r.AssignableLevelKey == "workspace");
    }

    [Fact]
    public async Task ListAtAsync_FiltersByOwnerAndAssignableLevelKeys()
    {
        var acme = Guid.NewGuid();
        await _db.AddAsync(
            RoleAt(TenantScope(acme), "Acme Member"),
            RoleAt(TenantScope(acme), "Case Reviewer", ScopedRepositoriesFixture.Workspace.Id));
        var chain = TenantChain((acme, "Acme"));
        await using var context = _db.CreateContext();
        var roles = _db.Roles(context);

        async Task<IEnumerable<string>> NamesAsync(string filter, string value)
            => (await roles.ListAtAsync(chain, new FilterParams { PageSize = 100, Filters = new() { [filter] = value } })).Data!.Items.Select(r => r.Name);

        (await NamesAsync("ownerLevel", "tenant")).Should().BeEquivalentTo(["Acme Member", "Case Reviewer"]);
        (await NamesAsync("ownerLevel", "system")).Should().BeEquivalentTo([AuthRoleNames.TenantAdmin, "Workspace Admin"]);
        (await NamesAsync("assignableLevel", "workspace")).Should().BeEquivalentTo(["Case Reviewer", "Workspace Admin"]);
        (await NamesAsync("assignableLevel", "nonsense")).Should().BeEmpty();
    }

    [Fact]
    public async Task ListAtAsync_CountsMembersAtTheScopeOnly()
    {
        var (acme, west) = (Guid.NewGuid(), Guid.NewGuid());
        var role = RoleAt(TenantScope(acme), "Acme Viewer");
        await _db.AddAsync(role);
        var (active, pending, elsewhere) = (await _db.AddUserAsync(), await _db.AddUserAsync(), await _db.AddUserAsync());
        await _db.AddAsync(
            MemberAt(active, TenantScope(acme)), AssignmentAt(active, role.Id, TenantScope(acme)),
            AssignmentAt(active, role.Id, TenantScope(acme), RoleAssignmentSource.Invitation),
            MemberAt(pending, TenantScope(acme), MembershipStatus.Pending), AssignmentAt(pending, role.Id, TenantScope(acme)),
            MemberAt(elsewhere, TenantScope(west)), AssignmentAt(elsewhere, role.Id, TenantScope(west)));
        await using var context = _db.CreateContext();

        var row = (await _db.Roles(context).GetAtAsync(role.Id, TenantChain((acme, "Acme")))).Data!;

        row.ActiveMemberCount.Should().Be(1);
        row.PendingMemberCount.Should().Be(1);
    }

    [Fact]
    public async Task GetAtAsync_ASiblingsRole_NotFound()
    {
        var (acme, east) = (Guid.NewGuid(), Guid.NewGuid());
        var sibling = RoleAt(TenantScope(east), "East Editor");
        await _db.AddAsync(sibling);
        await using var context = _db.CreateContext();

        (await _db.Roles(context).GetAtAsync(sibling.Id, TenantChain((acme, "Acme")))).StatusCode.Should().Be(404);
        (await _db.Roles(context).GetAtAsync(_db.SuperAdminId, TenantChain((acme, "Acme")))).StatusCode.Should().Be(404,
            "the SuperAdmin is assignable only at System, above a tenant");
    }

    [Fact]
    public async Task GetUsageAsync_CountsHoldersAtEveryScope()
    {
        var (acme, ws) = (Guid.NewGuid(), Guid.NewGuid());
        var role = RoleAt(TenantScope(acme), "Case Reviewer", ScopedRepositoriesFixture.Workspace.Id);
        await _db.AddAsync(role);
        var user = await _db.AddUserAsync();
        await _db.AddAsync(AssignmentAt(user, role.Id, WorkspaceScope(ws)));
        await using var context = _db.CreateContext();
        var roles = new GroundUp.Auth.Repositories.RoleRepository(context, new FixedTenant(acme), _db.Levels);

        var usage = (await roles.GetUsageAsync(role.Id)).Data!;

        usage.Holders.Should().Be(1);
        usage.IsUnused.Should().BeFalse();
    }

    [Fact]
    public async Task Policies_ListAtAsync_OwnAndInherited_RoleCountOnlyVisibleRoles()
    {
        var (acme, west, east) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var shared = PolicyAt(TenantScope(acme), "Readers");
        var own = PolicyAt(TenantScope(west), "West Writers");
        var sibling = PolicyAt(TenantScope(east), "East Writers");
        var westRole = RoleAt(TenantScope(west), "West Editor");
        var eastRole = RoleAt(TenantScope(east), "East Editor");
        await _db.AddAsync(shared, own, sibling, westRole, eastRole);
        await _db.AddAsync(
            new RolePolicy { RoleId = westRole.Id, PolicyId = shared.Id },
            new RolePolicy { RoleId = eastRole.Id, PolicyId = shared.Id });
        await using var context = _db.CreateContext();

        var page = (await _db.Policies(context).ListAtAsync(TenantChain((west, "Acme West"), (acme, "Acme")), new FilterParams { PageSize = 100 })).Data!;

        page.Items.Select(p => p.Name).Should().BeEquivalentTo(["Readers", "West Writers"]);
        var readers = page.Items.Single(p => p.Name == "Readers");
        readers.IsInherited.Should().BeTrue();
        readers.OwnerName.Should().Be("Acme");
        readers.RoleCount.Should().Be(1, "East's role is not visible at West");
        page.Items.Single(p => p.Name == "West Writers").IsInherited.Should().BeFalse();
    }

    [Fact]
    public async Task Policies_GetAtAsync_ASiblingsPolicy_NotFound()
    {
        var (acme, east) = (Guid.NewGuid(), Guid.NewGuid());
        var sibling = PolicyAt(TenantScope(east), "East Writers");
        await _db.AddAsync(sibling);
        await using var context = _db.CreateContext();

        (await _db.Policies(context).GetAtAsync(sibling.Id, TenantChain((acme, "Acme")))).StatusCode.Should().Be(404);
    }

    private sealed class FixedTenant(Guid tenantId) : GroundUp.Core.Abstractions.ITenantContext
    {
        public Guid TenantId { get; } = tenantId;
    }
}
