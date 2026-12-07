using FluentAssertions;
using GroundUp.Auth.Core.Dtos;
using GroundUp.Auth.Core.Entities;
using GroundUp.Auth.Core.Enums;
using GroundUp.Auth.Repositories;
using GroundUp.Core.Models;
using GroundUp.Core.Scopes;
using GroundUp.Tests.Integration.Scopes;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using static GroundUp.Tests.Integration.Auth.Repositories.ScopedRepositoriesFixture;

namespace GroundUp.Tests.Integration.Auth.Repositories;

/// <summary>
/// Memberships at any scope (GU-105 task 6.2), assignments read at scopes and the System Admin check
/// (6.3), and the pending-user merge with scoped memberships (6.4, G6).
/// </summary>
[Collection("ScopedRepositories")]
public sealed class ScopedMembershipAndGrantRepositoryTests
{
    private readonly ScopedRepositoriesFixture _db;

    public ScopedMembershipAndGrantRepositoryTests(ScopedRepositoriesFixture db)
    {
        _db = db;
    }

    // ── Memberships ──────────────────────────────────────────────

    [Fact]
    public async Task AddAsync_WithTheUsersParent_StoresTheLink_AndGetAsyncReadsIt()
    {
        var (acme, ws) = (Guid.NewGuid(), Guid.NewGuid());
        var user = await _db.AddUserAsync();
        await using var context = _db.CreateContext();
        var memberships = _db.Memberships(context);

        var parent = await memberships.AddAsync(new MembershipDto(Guid.Empty, user, TestLevels.TenantId, acme, null, "ext", MembershipStatus.Active));
        var child = await memberships.AddAsync(new MembershipDto(
            Guid.Empty, user, Workspace.Id, ws, parent.Data!.Id, null, MembershipStatus.Pending));

        child.StatusCode.Should().Be(201);
        var read = (await memberships.GetAsync(user, WorkspaceScope(ws))).Data!;
        read.ParentMembershipId.Should().Be(parent.Data.Id);
        read.Status.Should().Be(MembershipStatus.Pending);
        (await memberships.GetAsync(user, TenantScope(ws))).StatusCode.Should().Be(404, "the level is part of the scope");
    }

    [Fact]
    public async Task AddAsync_AnotherUsersParent_400_AndADuplicate_409()
    {
        var acme = Guid.NewGuid();
        var (user, other) = (await _db.AddUserAsync(), await _db.AddUserAsync());
        await using var context = _db.CreateContext();
        var memberships = _db.Memberships(context);
        var othersMembership = (await memberships.AddAsync(new MembershipDto(Guid.Empty, other, TestLevels.TenantId, acme, null, null, MembershipStatus.Active))).Data!;

        (await memberships.AddAsync(new MembershipDto(Guid.Empty, user, Workspace.Id, Guid.NewGuid(), othersMembership.Id, null, MembershipStatus.Active)))
            .StatusCode.Should().Be(400);
        await memberships.AddAsync(new MembershipDto(Guid.Empty, user, TestLevels.TenantId, acme, null, null, MembershipStatus.Active));
        (await memberships.AddAsync(new MembershipDto(Guid.Empty, user, TestLevels.TenantId, acme, null, null, MembershipStatus.Pending)))
            .StatusCode.Should().Be(409);
    }

    [Fact]
    public async Task ListAtAsync_MembersOfTheScopeWithTheirRolesThere()
    {
        var (ws, otherWs) = (Guid.NewGuid(), Guid.NewGuid());
        var role = RoleAt(WorkspaceScope(ws), "Clerk");
        await _db.AddAsync(role);
        var (member, pending, departed) = (await _db.AddUserAsync(), await _db.AddUserAsync(), await _db.AddUserAsync());
        await _db.AddAsync(
            MemberAt(member, WorkspaceScope(ws)), AssignmentAt(member, role.Id, WorkspaceScope(ws)),
            MemberAt(member, WorkspaceScope(otherWs)), AssignmentAt(member, _db.WorkspaceAdminId, WorkspaceScope(otherWs)),
            MemberAt(pending, WorkspaceScope(ws), MembershipStatus.Pending),
            MemberAt(departed, WorkspaceScope(ws), MembershipStatus.Inactive));
        await using var context = _db.CreateContext();

        var page = (await _db.Memberships(context).ListAtAsync(WorkspaceScope(ws), new FilterParams { PageSize = 50 })).Data!;

        page.Items.Select(m => m.UserId).Should().BeEquivalentTo([member, pending]);
        page.Items.Single(m => m.UserId == member).Roles.Should().ContainSingle().Which.RoleName.Should().Be("Clerk");
    }

    [Fact]
    public async Task SetStatusAsync_ChangesTheStatus_UnknownIs404()
    {
        var user = await _db.AddUserAsync();
        var membership = MemberAt(user, TenantScope(Guid.NewGuid()));
        await _db.AddAsync(membership);
        await using var context = _db.CreateContext();
        var memberships = _db.Memberships(context);

        (await memberships.SetStatusAsync(membership.Id, MembershipStatus.Inactive)).Success.Should().BeTrue();
        (await memberships.SetStatusAsync(Guid.NewGuid(), MembershipStatus.Inactive)).StatusCode.Should().Be(404);
        (await context.Memberships.AsNoTracking().SingleAsync(m => m.Id == membership.Id)).Status.Should().Be(MembershipStatus.Inactive);
    }

    [Fact]
    public async Task GetSubtreeAsync_TheMembershipAndEverythingBelow_TopDown_OnlyTheUsers()
    {
        var (user, other) = (await _db.AddUserAsync(), await _db.AddUserAsync());
        var top = MemberAt(user, TenantScope(Guid.NewGuid()));
        await _db.AddAsync(top);
        var child = MemberAt(user, TenantScope(Guid.NewGuid()), parentId: top.Id);
        var sibling = MemberAt(user, TenantScope(Guid.NewGuid()));
        await _db.AddAsync(child, sibling);
        var grandchild = MemberAt(user, WorkspaceScope(Guid.NewGuid()), parentId: child.Id);
        await _db.AddAsync(grandchild);
        await using var context = _db.CreateContext();
        var memberships = _db.Memberships(context);

        var subtree = (await memberships.GetSubtreeAsync(user, top.Id)).Data!;

        subtree.Select(m => m.Id).Should().Equal(top.Id, child.Id, grandchild.Id);
        (await memberships.GetSubtreeAsync(other, top.Id)).Data.Should().BeEmpty();
    }

    [Fact]
    public async Task LockAsync_InATransaction_HoldsTheRowsAgainstAnotherLocker()
    {
        var user = await _db.AddUserAsync();
        var membership = MemberAt(user, TenantScope(Guid.NewGuid()));
        await _db.AddAsync(membership);
        await using var context = _db.CreateContext();
        await using var transaction = await context.Database.BeginTransactionAsync();

        var locked = await _db.Memberships(context).LockAsync([membership.Id, Guid.NewGuid()]);

        locked.Should().Equal(membership.Id);
        await using var other = _db.CreateContext();
        await using var otherTransaction = await other.Database.BeginTransactionAsync();
        var lockAgain = () => other.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT 1 FROM \"AuthMemberships\" WHERE \"Id\" = {membership.Id} FOR UPDATE NOWAIT");
        (await lockAgain.Should().ThrowAsync<PostgresException>()).Which.SqlState.Should().Be("55P03");
    }

    // ── Grants at scopes and the System Admin check ──────────────

    [Fact]
    public async Task GetScopedGrantsAsync_ActiveMembershipAtTheSameScopeOnly_WithPoliciesAndBuiltIns()
    {
        var (acme, ws) = (Guid.NewGuid(), Guid.NewGuid());
        var role = RoleAt(TenantScope(acme), "Case Reviewer", Workspace.Id);
        var policy = PolicyAt(TenantScope(acme), "Reads cases");
        var permission = new Permission { Key = $"cases.read.{Guid.NewGuid():N}", Name = "Read cases", Module = "cases" };
        await _db.AddAsync(role, policy, permission);
        await _db.AddAsync(new RolePolicy { RoleId = role.Id, PolicyId = policy.Id },
            new PolicyPermission { PolicyId = policy.Id, PermissionId = permission.Id, Effect = PermissionEffect.Allow });
        var (user, pendingUser) = (await _db.AddUserAsync(), await _db.AddUserAsync());
        await _db.AddAsync(
            MemberAt(user, WorkspaceScope(ws)), AssignmentAt(user, role.Id, WorkspaceScope(ws)),
            MemberAt(user, TenantScope(acme)), AssignmentAt(user, _db.TenantAdminId, TenantScope(acme)),
            AssignmentAt(user, role.Id, TenantScope(Guid.NewGuid())),
            MemberAt(pendingUser, WorkspaceScope(ws), MembershipStatus.Pending), AssignmentAt(pendingUser, role.Id, WorkspaceScope(ws)));
        await using var context = _db.CreateContext();
        var userRoles = _db.UserRoles(context);

        var grants = (await userRoles.GetScopedGrantsAsync(user, [ws, acme, ScopeIds.System])).Data!;

        grants.Should().BeEquivalentTo(new[]
        {
            new ScopedGrantDto(Workspace.Id, ws, role.Id, "Case Reviewer", false, Workspace.Id, policy.Id, "Reads cases", permission.Key, PermissionEffect.Allow),
            new ScopedGrantDto(TestLevels.TenantId, acme, _db.TenantAdminId, GroundUp.Auth.Core.AuthRoleNames.TenantAdmin, true, TestLevels.TenantId, null, null, null, null)
        });
        (await userRoles.GetScopedGrantsAsync(pendingUser, [ws])).Data.Should().BeEmpty("a pending member's roles have no effect");
        (await userRoles.GetScopedGrantsAsync(user, [])).Data.Should().BeEmpty();
    }

    [Fact]
    public async Task IsSystemAdminAsync_TheBuiltInAtSystemThroughAnActiveSystemMembership()
    {
        var system = new ScopeRef(TestLevels.SystemId, ScopeIds.System);
        var (admin, inactive, impostor, tenantOnly) = (await _db.AddUserAsync(), await _db.AddUserAsync(), await _db.AddUserAsync(), await _db.AddUserAsync());
        var lookalike = RoleAt(TenantScope(Guid.NewGuid()), GroundUp.Auth.Core.AuthRoleNames.SystemAdmin);
        lookalike.RoleType = RoleType.System;
        await _db.AddAsync(lookalike);
        await _db.AddAsync(
            MemberAt(admin, system), AssignmentAt(admin, _db.SuperAdminId, system),
            MemberAt(inactive, system, MembershipStatus.Inactive), AssignmentAt(inactive, _db.SuperAdminId, system),
            MemberAt(impostor, TenantScope(lookalike.OwnerScopeId)), AssignmentAt(impostor, lookalike.Id, TenantScope(lookalike.OwnerScopeId)),
            AssignmentAt(tenantOnly, _db.SuperAdminId, system));
        await using var context = _db.CreateContext();
        var userRoles = _db.UserRoles(context);

        (await userRoles.IsSystemAdminAsync(admin)).Should().BeTrue();
        (await userRoles.IsSystemAdminAsync(inactive)).Should().BeFalse();
        (await userRoles.IsSystemAdminAsync(impostor)).Should().BeFalse("a tenant's role named SuperAdmin is not the built-in");
        (await userRoles.IsSystemAdminAsync(tenantOnly)).Should().BeFalse("no System membership");
    }

    [Fact]
    public async Task GetHolderIdsAtAsync_ActiveHoldersAtTheScope_OnceEach()
    {
        var (ws, otherWs) = (Guid.NewGuid(), Guid.NewGuid());
        var (holder, pending, elsewhere) = (await _db.AddUserAsync(), await _db.AddUserAsync(), await _db.AddUserAsync());
        await _db.AddAsync(
            MemberAt(holder, WorkspaceScope(ws)),
            AssignmentAt(holder, _db.WorkspaceAdminId, WorkspaceScope(ws)),
            AssignmentAt(holder, _db.WorkspaceAdminId, WorkspaceScope(ws), RoleAssignmentSource.Provisioning),
            MemberAt(pending, WorkspaceScope(ws), MembershipStatus.Pending), AssignmentAt(pending, _db.WorkspaceAdminId, WorkspaceScope(ws)),
            MemberAt(elsewhere, WorkspaceScope(otherWs)), AssignmentAt(elsewhere, _db.WorkspaceAdminId, WorkspaceScope(otherWs)));
        await using var context = _db.CreateContext();

        var holders = (await _db.UserRoles(context).GetHolderIdsAtAsync(_db.WorkspaceAdminId, WorkspaceScope(ws))).Data!;

        holders.Should().Equal(holder);
    }

    // ── The pending-user merge (G6) ──────────────────────────────

    [Fact]
    public async Task MergePendingUserAsync_KeptMembershipTakesTheDroppedOnesChildren()
    {
        var (acme, ws) = (Guid.NewGuid(), Guid.NewGuid());
        var pending = await _db.AddUserAsync();
        var existing = await _db.AddUserAsync($"kc-{Guid.NewGuid():N}");
        var keptTenant = MemberAt(existing, TenantScope(acme));
        var pendingTenant = MemberAt(pending, TenantScope(acme), MembershipStatus.Pending);
        await _db.AddAsync(keptTenant, pendingTenant);
        var pendingWorkspace = MemberAt(pending, WorkspaceScope(ws), MembershipStatus.Pending, pendingTenant.Id);
        await _db.AddAsync(pendingWorkspace);

        await using (var context = _db.CreateContext())
        {
            (await new UserRepository(context).MergePendingUserAsync(pending, existing)).Success.Should().BeTrue();
        }

        await using var verify = _db.CreateContext();
        var rows = await verify.Memberships.AsNoTracking().Where(m => m.ScopeId == acme || m.ScopeId == ws).ToListAsync();
        rows.Should().HaveCount(2);
        rows.Should().OnlyContain(m => m.UserId == existing);
        rows.Single(m => m.ScopeId == ws).ParentMembershipId.Should().Be(keptTenant.Id);
    }
}
