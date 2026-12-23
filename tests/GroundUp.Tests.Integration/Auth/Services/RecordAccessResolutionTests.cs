using FluentAssertions;
using GroundUp.Auth.Core.Dtos;
using GroundUp.Auth.Core.Entities;
using GroundUp.Auth.Core.Enums;
using GroundUp.Auth.Services;
using GroundUp.Auth.Services.Authorization;
using GroundUp.Auth.Services.Configuration;
using GroundUp.Core.Abstractions;
using GroundUp.Core.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;
using NSubstitute;

namespace GroundUp.Tests.Integration.Auth.Services;

/// <summary>
/// <see cref="RecordAccessResolver"/> over Postgres (GU-40): the roles a person holds become pair keys, the policies
/// of the scope's chain that allow or deny the key are found, and a built-in Admin or a System Admin gets no bypass.
/// </summary>
[Collection("AuthPostgres")]
public sealed class RecordAccessResolutionTests : AuthIntegrationTestBase
{
    private readonly string _key = $"records.read.{Guid.NewGuid():N}";

    public RecordAccessResolutionTests(AuthPostgresFixture fixture) : base(fixture) { }

    [Fact]
    public async Task Resolve_AMember_GetsThePairKeyOfTheirRole_AndTheChainsAllowingAndDenyingPolicies()
    {
        var org = await SeedOrganizationAsync();
        var otherTenant = await SeedTenantAsync("Other", $"other-{Guid.NewGuid():N}");
        var elsewhere = await SeedPolicyAsync(otherTenant, "Elsewhere", PermissionEffect.Allow);

        var access = await ResolverFor(org.TenantId, org.MemberId).ResolveAsync(_key, [TestPermissionServices.Scope(org.TenantId)]);

        var scope = access.For(TestPermissionServices.Scope(org.TenantId));
        scope.FeatureHeld.Should().BeTrue();
        scope.PairKeys.Should().Equal(AccessPairKey.Of(org.TenantId, org.DeveloperRoleId));
        access.AllowingPolicies.Should().BeEquivalentTo([org.FeaturePolicyId, org.IssueWorkerPolicyId]);
        access.DenyingPolicies.Should().Equal(org.NoAccessPolicyId);
        access.AllowingPolicies.Should().NotContain(elsewhere);
    }

    [Fact]
    public async Task Resolve_ARoleWithNoPolicies_StillGivesItsPairKey()
    {
        var org = await SeedOrganizationAsync();
        var roles = CreateRoleRepository(org.TenantId);
        var securityTeam = await roles.AddAsync(new RoleDto(Guid.Empty, "Security team", null, RoleType.Application, org.TenantId, false));
        (await CreateUserRoleRepository(org.TenantId).AddAsync(new UserRoleDto(Guid.Empty, org.MemberId, securityTeam.Data!.Id, org.TenantId))).Success.Should().BeTrue();

        var scope = (await ResolverFor(org.TenantId, org.MemberId).ResolveAsync(_key, [TestPermissionServices.Scope(org.TenantId)]))
            .For(TestPermissionServices.Scope(org.TenantId));

        scope.PairKeys.Should().BeEquivalentTo([AccessPairKey.Of(org.TenantId, org.DeveloperRoleId), AccessPairKey.Of(org.TenantId, securityTeam.Data.Id)]);
    }

    [Fact]
    public async Task Resolve_ATenantAdmin_HoldsTheFeature_ButOnlyTheKeyOfTheAdminRole()
    {
        var org = await SeedOrganizationAsync();
        var admin = await SeedUserAsync($"ext-{Guid.NewGuid():N}", $"admin-{Guid.NewGuid():N}@test.com");
        await SeedMembershipAsync(admin, org.TenantId);
        var adminRole = await EnsureBuiltInAdminAsync(system: false);
        (await CreateUserRoleRepository(org.TenantId).AddAsync(new UserRoleDto(Guid.Empty, admin, adminRole, org.TenantId))).Success.Should().BeTrue();

        var scope = (await ResolverFor(org.TenantId, admin).ResolveAsync(_key, [TestPermissionServices.Scope(org.TenantId)]))
            .For(TestPermissionServices.Scope(org.TenantId));

        scope.FeatureHeld.Should().BeTrue();
        scope.PairKeys.Should().Equal(AccessPairKey.Of(org.TenantId, adminRole));
    }

    [Fact]
    public async Task Resolve_ASystemAdmin_HoldsTheFeature_WithNoKeyOfTheOrganizationsRoles()
    {
        var org = await SeedOrganizationAsync();
        var systemAdmin = await SeedUserAsync($"ext-{Guid.NewGuid():N}", $"sys-{Guid.NewGuid():N}@test.com");
        await SeedSystemAdminAsync(systemAdmin);

        var scope = (await ResolverFor(org.TenantId, systemAdmin).ResolveAsync(_key, [TestPermissionServices.Scope(org.TenantId)]))
            .For(TestPermissionServices.Scope(org.TenantId));

        scope.FeatureHeld.Should().BeTrue();
        scope.PairKeys.Should().NotContain(AccessPairKey.Of(org.TenantId, org.DeveloperRoleId));
    }

    [Fact]
    public async Task GetPolicyIdsForPermission_OnlyThePoliciesOfTheGivenScopes()
    {
        var org = await SeedOrganizationAsync();

        var result = await CreatePolicyRepository(org.TenantId).GetPolicyIdsForPermissionAsync(_key, [Guid.NewGuid()]);

        result.Success.Should().BeTrue();
        result.Data!.Allowing.Should().BeEmpty();
        result.Data.Denying.Should().BeEmpty();
    }

    private RecordAccessResolver ResolverFor(Guid tenantId, Guid userId)
    {
        var cache = new MemoryCache(new MemoryCacheOptions());
        var versions = new PermissionCacheVersions();
        var user = Substitute.For<ICurrentUser>();
        user.UserId.Returns(userId);
        return new RecordAccessResolver(
            user,
            new RecordAccessScope(),
            TestPermissionServices.Create(DbContext, CreateUserRoleRepository(tenantId), tenantId, cache, versions),
            CreatePolicyRepository(tenantId),
            TestPermissionServices.Chains(DbContext, cache),
            cache,
            versions,
            Options.Create(new AuthOptions { PermissionCacheTtlMinutes = 15 }));
    }

    /// <summary>
    /// An organization where the member holds Developer, whose own policy (Feature) allows the key; two more policies
    /// for object-level grants: Issue worker (Allow) and No access (Deny).
    /// </summary>
    private async Task<Organization> SeedOrganizationAsync()
    {
        var tenantId = await SeedTenantAsync("Records", $"records-{Guid.NewGuid():N}");
        var member = await SeedUserAsync($"ext-{Guid.NewGuid():N}", $"member-{Guid.NewGuid():N}@test.com");
        await SeedMembershipAsync(member, tenantId);
        var feature = await SeedPolicyAsync(tenantId, "Feature", PermissionEffect.Allow);
        var issueWorker = await SeedPolicyAsync(tenantId, "Issue worker", PermissionEffect.Allow);
        var noAccess = await SeedPolicyAsync(tenantId, "No access", PermissionEffect.Deny);
        var roles = CreateRoleRepository(tenantId);
        var developer = await roles.AddAsync(new RoleDto(Guid.Empty, "Developer", null, RoleType.Application, tenantId, false));
        (await roles.AssignPolicyAsync(developer.Data!.Id, feature)).Success.Should().BeTrue();
        (await CreateUserRoleRepository(tenantId).AddAsync(new UserRoleDto(Guid.Empty, member, developer.Data.Id, tenantId))).Success.Should().BeTrue();
        return new Organization(tenantId, member, developer.Data.Id, feature, issueWorker, noAccess);
    }

    private async Task<Guid> SeedPolicyAsync(Guid tenantId, string name, PermissionEffect effect)
    {
        var permissionId = await DbContext.Permissions.Where(p => p.Key == _key).Select(p => (Guid?)p.Id).FirstOrDefaultAsync()
            ?? await SeedPermissionAsync(_key, "Read records", "records");
        var policies = CreatePolicyRepository(tenantId);
        var policy = await policies.AddAsync(new PolicyDto(Guid.Empty, name, null, tenantId));
        (await policies.AssignPermissionAsync(policy.Data!.Id, permissionId)).Success.Should().BeTrue();
        if (effect == PermissionEffect.Deny)
        {
            await DbContext.Set<PolicyPermission>()
                .Where(pp => pp.PolicyId == policy.Data.Id)
                .ExecuteUpdateAsync(s => s.SetProperty(pp => pp.Effect, PermissionEffect.Deny));
        }

        return policy.Data.Id;
    }

    private sealed record Organization(Guid TenantId, Guid MemberId, Guid DeveloperRoleId, Guid FeaturePolicyId, Guid IssueWorkerPolicyId, Guid NoAccessPolicyId);
}
