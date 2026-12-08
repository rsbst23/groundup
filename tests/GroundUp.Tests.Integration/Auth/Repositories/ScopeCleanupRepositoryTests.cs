using FluentAssertions;
using GroundUp.Auth.Data.Postgres;
using GroundUp.Auth.Repositories;
using GroundUp.Tests.Integration.Scopes;
using Microsoft.EntityFrameworkCore;

namespace GroundUp.Tests.Integration.Auth.Repositories;

/// <summary>
/// GU-105 task 9b against real Postgres: a deleted scope's memberships (and those below them),
/// assignments, roles and policies go, deepest membership first; nothing goes while a role it owns is
/// used in another scope. Tenants stand in for the levels below.
/// </summary>
[Collection("AuthPostgres")]
public sealed class ScopeCleanupRepositoryTests : AuthIntegrationTestBase
{
    public ScopeCleanupRepositoryTests(AuthPostgresFixture fixture) : base(fixture) { }

    [Fact]
    public async Task DeleteScopeAccess_RemovesMembershipsBelowAssignmentsRolesAndPolicies()
    {
        var parentId = await SeedTenantAsync("Parent", $"p-{Guid.NewGuid():N}");
        var childId = await SeedTenantAsync("Child", $"c-{Guid.NewGuid():N}", parentId);
        var grandchildId = await SeedTenantAsync("Grandchild", $"g-{Guid.NewGuid():N}", childId);
        var userId = await SeedUserAsync($"ext-{Guid.NewGuid():N}", $"u-{Guid.NewGuid():N}@test.com");
        var parentMembership = await SeedMembershipAsync(userId, parentId);
        var child = TestLevels.Membership(userId, childId);
        child.ParentMembershipId = parentMembership;
        DbContext.Memberships.Add(child);
        await DbContext.SaveChangesAsync();
        var grandchild = TestLevels.Membership(userId, grandchildId);
        grandchild.ParentMembershipId = child.Id;
        DbContext.Memberships.Add(grandchild);
        var role = TestLevels.Role(childId, "Child role");
        var policy = TestLevels.Policy(childId, "Child policy");
        DbContext.Roles.Add(role);
        DbContext.Policies.Add(policy);
        await DbContext.SaveChangesAsync();
        DbContext.Set<GroundUp.Auth.Core.Entities.RolePolicy>().Add(new() { RoleId = role.Id, PolicyId = policy.Id });
        DbContext.UserRoles.Add(TestLevels.Assignment(userId, role.Id, childId));
        await DbContext.SaveChangesAsync();
        await using var context = Fixture.CreateContext();

        var result = await new ScopeCleanupRepository(context, new MembershipTreeQuery(context)).DeleteScopeAccessAsync(childId);

        result.Success.Should().BeTrue(result.Message);
        result.Data!.RemovedAssignments.Should().ContainSingle().Which.RoleId.Should().Be(role.Id);
        await using var verify = Fixture.CreateContext();
        (await verify.Memberships.Where(m => m.UserId == userId).Select(m => m.ScopeId).ToListAsync()).Should().Equal(parentId);
        (await verify.Roles.AnyAsync(r => r.Id == role.Id)).Should().BeFalse();
        (await verify.Policies.AnyAsync(p => p.Id == policy.Id)).Should().BeFalse();
    }

    [Fact]
    public async Task DeleteScopeAccess_RoleAssignedInAnotherScope_ConflictAndNothingDeleted()
    {
        var parentId = await SeedTenantAsync("Parent", $"p-{Guid.NewGuid():N}");
        var childId = await SeedTenantAsync("Child", $"c-{Guid.NewGuid():N}", parentId);
        var userId = await SeedUserAsync($"ext-{Guid.NewGuid():N}", $"u-{Guid.NewGuid():N}@test.com");
        await SeedMembershipAsync(userId, parentId);
        await SeedMembershipAsync(userId, childId);
        var parentRole = TestLevels.Role(parentId, "Parent role");
        DbContext.Roles.Add(parentRole);
        await DbContext.SaveChangesAsync();
        DbContext.UserRoles.Add(TestLevels.Assignment(userId, parentRole.Id, childId));
        await DbContext.SaveChangesAsync();
        await using var context = Fixture.CreateContext();

        var result = await new ScopeCleanupRepository(context, new MembershipTreeQuery(context)).DeleteScopeAccessAsync(parentId);

        result.StatusCode.Should().Be(409);
        await using var verify = Fixture.CreateContext();
        (await verify.Memberships.CountAsync(m => m.UserId == userId)).Should().Be(2);
        (await verify.Roles.AnyAsync(r => r.Id == parentRole.Id)).Should().BeTrue();
    }
}
