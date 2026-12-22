using Microsoft.Extensions.DependencyInjection;
using FluentAssertions;
using GroundUp.Auth.Core;
using GroundUp.Auth.Core.Dtos;
using GroundUp.Auth.Core.Enums;
using GroundUp.Auth.Data.Postgres;
using GroundUp.Auth.Repositories;
using GroundUp.Auth.Services;
using GroundUp.Auth.Services.Membership;
using GroundUp.Auth.Services.Revocation;
using GroundUp.Auth.Services.Roles;
using GroundUp.Core.Abstractions;
using GroundUp.Core.Scopes;
using GroundUp.Data.Postgres;
using GroundUp.Tests.Integration.Scopes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace GroundUp.Tests.Integration.Auth.Services;

/// <summary>
/// GU-105 task 9a against real Postgres: members of a scope with the real repositories, unit of work
/// and row locks. Removing ends the memberships below in one transaction; adding needs an Active
/// membership of the scope above; adding again leaves the memberships below Inactive (G7).
/// Tenants stand in for the levels below (a child tenant under its parent).
/// </summary>
[Collection("AuthPostgres")]
public sealed class MemberManagementServiceIntegrationTests : AuthIntegrationTestBase
{
    public MemberManagementServiceIntegrationTests(AuthPostgresFixture fixture) : base(fixture) { }

    [Fact]
    public async Task RemoveMemberAsync_AtTheParent_EndsTheChildMembershipsAndTheirRoles()
    {
        var org = await SeedTreeAsync();
        await using var context = Fixture.CreateContext();

        var result = await CreateService(context, org.AdminId, org.ParentId).RemoveMemberAsync(org.MemberId);

        result.Success.Should().BeTrue(result.Message);
        await using var verify = Fixture.CreateContext();
        var memberships = await verify.Memberships.AsNoTracking().Where(m => m.UserId == org.MemberId).ToListAsync();
        memberships.Should().HaveCount(3).And.OnlyContain(m => m.Status == MembershipStatus.Inactive);
        (await verify.UserRoles.CountAsync(ur => ur.UserId == org.MemberId)).Should().Be(0);
    }

    [Fact]
    public async Task AddMemberAsync_ChildOfTheirScope_AddedUnderTheParentMembership()
    {
        var org = await SeedTreeAsync();
        var newcomer = await SeedUserAsync($"ext-{Guid.NewGuid():N}", $"n-{Guid.NewGuid():N}@test.com");
        var parentMembership = await SeedMembershipAsync(newcomer, org.ParentId);
        await using var context = Fixture.CreateContext();

        var result = await CreateService(context, org.AdminId, org.ChildId).AddMemberAsync(newcomer);

        result.StatusCode.Should().Be(201, result.Message);
        result.Data!.ParentMembershipId.Should().Be(parentMembership);
        result.Data.Status.Should().Be(MembershipStatus.Active);
    }

    [Fact]
    public async Task AddMemberAsync_NotAMemberOfTheScopeAbove_NotAMemberAndNothingAdded()
    {
        var org = await SeedTreeAsync();
        var outsider = await SeedUserAsync($"ext-{Guid.NewGuid():N}", $"o-{Guid.NewGuid():N}@test.com");
        await using var context = Fixture.CreateContext();

        var result = await CreateService(context, org.AdminId, org.ChildId).AddMemberAsync(outsider);

        result.ErrorCode.Should().Be(AuthErrorCodes.NotAMember);
        (await context.Memberships.AnyAsync(m => m.UserId == outsider)).Should().BeFalse();
    }

    [Fact]
    public async Task AddMemberAsync_ParentRule_AfterRemoval_ReactivatesOnly_TheMembershipsBelowStayInactive()
    {
        var org = await SeedTreeAsync();
        await using (var context = Fixture.CreateContext())
        {
            (await CreateService(context, org.AdminId, org.ChildId, MembershipRule.Parent).RemoveMemberAsync(org.MemberId)).Success.Should().BeTrue();
        }

        await using (var context = Fixture.CreateContext())
        {
            var again = await CreateService(context, org.AdminId, org.ChildId, MembershipRule.Parent).AddMemberAsync(org.MemberId);
            again.StatusCode.Should().Be(200, again.Message);
        }

        await using var verify = Fixture.CreateContext();
        var byScope = await verify.Memberships.AsNoTracking().Where(m => m.UserId == org.MemberId).ToDictionaryAsync(m => m.ScopeId);
        byScope[org.ParentId].Status.Should().Be(MembershipStatus.Active);
        byScope[org.ChildId].Status.Should().Be(MembershipStatus.Active);
        byScope[org.GrandchildId].Status.Should().Be(MembershipStatus.Inactive);
    }

    [Fact]
    public async Task RemoveMemberAsync_AnyAncestor_AtTheChild_TheGrandchildMovesUnderTheParentMembershipAndKeepsItsRole()
    {
        // Task 13: the member is still in the parent tenant, so the grandchild membership stays
        var org = await SeedTreeAsync();
        await using (var context = Fixture.CreateContext())
        {
            var result = await CreateService(context, org.AdminId, org.ChildId).RemoveMemberAsync(org.MemberId);
            result.Success.Should().BeTrue(result.Message);
        }

        await using var verify = Fixture.CreateContext();
        var byScope = await verify.Memberships.AsNoTracking().Where(m => m.UserId == org.MemberId).ToDictionaryAsync(m => m.ScopeId);
        byScope[org.ChildId].Status.Should().Be(MembershipStatus.Inactive);
        byScope[org.GrandchildId].Status.Should().Be(MembershipStatus.Active);
        byScope[org.GrandchildId].ParentMembershipId.Should().Be(byScope[org.ParentId].Id);
        (await verify.UserRoles.AnyAsync(ur => ur.UserId == org.MemberId && ur.ScopeId == org.GrandchildId)).Should().BeTrue();
        (await verify.UserRoles.AnyAsync(ur => ur.UserId == org.MemberId && ur.ScopeId == org.ChildId)).Should().BeFalse();
    }

    [Fact]
    public async Task RemoveMemberAsync_ParentRule_AtTheChild_EndsTheGrandchildToo()
    {
        var org = await SeedTreeAsync();
        await using (var context = Fixture.CreateContext())
        {
            var result = await CreateService(context, org.AdminId, org.ChildId, MembershipRule.Parent).RemoveMemberAsync(org.MemberId);
            result.Success.Should().BeTrue(result.Message);
        }

        await using var verify = Fixture.CreateContext();
        var byScope = await verify.Memberships.AsNoTracking().Where(m => m.UserId == org.MemberId).ToDictionaryAsync(m => m.ScopeId);
        byScope[org.ParentId].Status.Should().Be(MembershipStatus.Active);
        byScope[org.ChildId].Status.Should().Be(MembershipStatus.Inactive);
        byScope[org.GrandchildId].Status.Should().Be(MembershipStatus.Inactive);
    }

    [Fact]
    public async Task AddMemberAsync_AnyAncestor_OnlyASystemMember_AddedUnderTheSystemMembership()
    {
        var org = await SeedTreeAsync();
        var staff = await SeedUserAsync($"ext-{Guid.NewGuid():N}", $"s-{Guid.NewGuid():N}@test.com");
        var systemMembership = await SeedMembershipAsync(staff, ScopeIds.System);
        await using var context = Fixture.CreateContext();

        var result = await CreateService(context, org.AdminId, org.ChildId).AddMemberAsync(staff);

        result.StatusCode.Should().Be(201, result.Message);
        result.Data!.ParentMembershipId.Should().Be(systemMembership);
    }

    [Fact]
    public async Task AddMemberAsync_ParentRule_OnlyASystemMember_NotAMember()
    {
        var org = await SeedTreeAsync();
        var staff = await SeedUserAsync($"ext-{Guid.NewGuid():N}", $"s-{Guid.NewGuid():N}@test.com");
        await SeedMembershipAsync(staff, ScopeIds.System);
        await using var context = Fixture.CreateContext();

        var result = await CreateService(context, org.AdminId, org.ChildId, MembershipRule.Parent).AddMemberAsync(staff);

        result.ErrorCode.Should().Be(AuthErrorCodes.NotAMember);
        (await context.Memberships.AnyAsync(m => m.UserId == staff && m.ScopeId == org.ChildId)).Should().BeFalse();
    }

    // ── Helpers ───────────────────────────────────────────────────

    private sealed record Tree(Guid ParentId, Guid ChildId, Guid GrandchildId, Guid AdminId, Guid MemberId);

    /// <summary>
    /// A top-level tenant with a child and a grandchild; its Tenant Admin (the caller, a member of the
    /// parent only); and a member of all three, with a role at each.
    /// </summary>
    private async Task<Tree> SeedTreeAsync()
    {
        var parentId = await SeedTenantAsync("Parent", $"p-{Guid.NewGuid():N}");
        var childId = await SeedTenantAsync("Child", $"c-{Guid.NewGuid():N}", parentId);
        var grandchildId = await SeedTenantAsync("Grandchild", $"g-{Guid.NewGuid():N}", childId);

        // A TenantAdmin row of this tenant, not the shared one: this collection's database is shared
        var adminRole = TestLevels.Role(parentId, AuthRoleNames.TenantAdmin);
        adminRole.IsBuiltIn = true;
        DbContext.Roles.Add(adminRole);
        var adminId = await SeedUserAsync($"ext-{Guid.NewGuid():N}", $"admin-{Guid.NewGuid():N}@test.com");
        await SeedMembershipAsync(adminId, parentId);
        DbContext.UserRoles.Add(TestLevels.Assignment(adminId, adminRole.Id, parentId, RoleAssignmentSource.Provisioning));

        var memberId = await SeedUserAsync($"ext-{Guid.NewGuid():N}", $"member-{Guid.NewGuid():N}@test.com");
        Guid? parentMembershipId = null;
        foreach (var scopeId in new[] { parentId, childId, grandchildId })
        {
            var membership = TestLevels.Membership(memberId, scopeId);
            membership.ParentMembershipId = parentMembershipId;
            DbContext.Memberships.Add(membership);
            var role = TestLevels.Role(scopeId, $"Editor {Guid.NewGuid():N}");
            DbContext.Roles.Add(role);
            await DbContext.SaveChangesAsync();
            DbContext.UserRoles.Add(TestLevels.Assignment(memberId, role.Id, scopeId));
            parentMembershipId = membership.Id;
        }

        await DbContext.SaveChangesAsync();
        return new Tree(parentId, childId, grandchildId, adminId, memberId);
    }

    private MemberManagementService CreateService(
        AuthDbContext context, Guid callerId, Guid currentTenantId, MembershipRule tenantRule = MembershipRule.AnyAncestor)
    {
        var currentUser = Substitute.For<ICurrentUser>();
        currentUser.UserId.Returns(callerId);
        var tenantContext = CreateTenantContext(currentTenantId);
        var levels = TestLevels.RegistryWith(tenantRule);
        var cache = new MemoryCache(new MemoryCacheOptions());
        var chains = TestPermissionServices.Chains(context, cache);
        var userRoles = new UserRoleRepository(context, tenantContext, TestLevels.Auth);
        var roles = new RoleRepository(context, tenantContext, TestLevels.Auth);
        var memberships = new MembershipRepository(context, new MembershipTreeQuery(context));
        var permissions = TestPermissionServices.Create(context, userRoles, currentTenantId, cache);
        var unitOfWork = new AuthDbContextUnitOfWork(context, new PostgresUniqueConstraintDetector(), new GroundUp.Data.Postgres.Outbox.PostgresOutboxStore<AuthDbContext>(context, new ServiceCollection().BuildServiceProvider().GetRequiredService<IServiceScopeFactory>(), false), NullLogger<AuthDbContextUnitOfWork>.Instance);
        var revoker = new ScopeAccessRevoker(new InMemoryTokenRevocationStore(TimeProvider.System), cache, NullLogger<ScopeAccessRevoker>.Instance);

        return new MemberManagementService(
            currentUser,
            new GroundUp.Services.Scopes.FixedCurrentScope(TestPermissionServices.Scope(currentTenantId)),
            chains,
            levels,
            new UserTenantRepository(context, tenantContext, TestLevels.Auth),
            memberships,
            userRoles,
            roles,
            CreateUserRepository(),
            new InvitationRepository(context),
            new RoleGrantPolicy(userRoles, roles, permissions, chains, levels, []),
            new LastAdminGuard(userRoles, chains, levels),
            new MembershipCascade(memberships, userRoles, unitOfWork, revoker, chains, levels),
            revoker,
            unitOfWork,
            permissions,
            NullLogger<MemberManagementService>.Instance);
    }
}
