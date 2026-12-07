using FluentAssertions;
using GroundUp.Auth.Core.Dtos;
using GroundUp.Auth.Core.Enums;
using GroundUp.Auth.Services;
using GroundUp.Auth.Services.Configuration;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

namespace GroundUp.Tests.Integration.Auth.Services;

/// <summary>
/// Integration tests verifying that system-level roles are resolved correctly.
/// (GU-105: whether someone is a System Admin is covered by the IsSystemAdminAsync repository tests.)
/// Policy resolution for system roles works when the role is accessible in the current tenant.
/// </summary>
[Collection("AuthPostgres")]
public sealed class SystemRoleResolutionTests : AuthIntegrationTestBase
{
    public SystemRoleResolutionTests(AuthPostgresFixture fixture) : base(fixture) { }

    [Fact]
    public async Task GetUserPermissionsAsync_SystemRole_PermissionsIncludedInResolution()
    {
        // Arrange — system role in the same tenant, permissions should be resolved
        var tenantId = await SeedTenantAsync("Test Tenant", $"tenant-{Guid.NewGuid():N}");
        var userId = await SeedUserAsync($"ext-{Guid.NewGuid():N}", "sysrole@test.com");

        var permId = await SeedPermissionAsync($"system.admin.{Guid.NewGuid():N}", "System Admin", "system");

        var roleRepo = CreateRoleRepository(tenantId);
        var policyRepo = CreatePolicyRepository(tenantId);
        var userRoleRepo = CreateUserRoleRepository(tenantId);

        var systemRole = await roleRepo.AddAsync(new RoleDto(Guid.Empty, "SuperAdmin", null, RoleType.System, tenantId, false));
        systemRole.Success.Should().BeTrue();

        var policy = await policyRepo.AddAsync(new PolicyDto(Guid.Empty, "System Policy", null, tenantId));
        await policyRepo.AssignPermissionAsync(policy.Data!.Id, permId);
        await roleRepo.AssignPolicyAsync(systemRole.Data!.Id, policy.Data!.Id);
        await SeedMembershipAsync(userId, tenantId);
        await userRoleRepo.AddAsync(new UserRoleDto(Guid.Empty, userId, systemRole.Data!.Id, tenantId));

        // Act — resolve permissions
        var permissionService = CreatePermissionService(tenantId);
        var permissions = await permissionService.GetUserPermissionsAsync(userId);

        // Assert — system role permissions are included
        permissions.Should().Contain(p => p.StartsWith("system.admin."));
    }

    [Fact]
    public async Task GetUserPermissionsAsync_SystemAndTenantRoles_UnionedCorrectly()
    {
        // Arrange — user has both a system role and a tenant-scoped role in the same tenant
        var tenantId = await SeedTenantAsync("Test Tenant", $"tenant-{Guid.NewGuid():N}");
        var userId = await SeedUserAsync($"ext-{Guid.NewGuid():N}", "both@test.com");

        var sysPerm = await SeedPermissionAsync($"sys.perm.{Guid.NewGuid():N}", "System Perm", "system");
        var tenantPerm = await SeedPermissionAsync($"tenant.perm.{Guid.NewGuid():N}", "Tenant Perm", "tenant");

        var roleRepo = CreateRoleRepository(tenantId);
        var policyRepo = CreatePolicyRepository(tenantId);
        var userRoleRepo = CreateUserRoleRepository(tenantId);

        // System role with its own policy/permission
        var sysRole = await roleRepo.AddAsync(new RoleDto(Guid.Empty, "SysRole", null, RoleType.System, tenantId, false));
        var sysPolicy = await policyRepo.AddAsync(new PolicyDto(Guid.Empty, "Sys Policy", null, tenantId));
        await policyRepo.AssignPermissionAsync(sysPolicy.Data!.Id, sysPerm);
        await roleRepo.AssignPolicyAsync(sysRole.Data!.Id, sysPolicy.Data!.Id);
        await SeedMembershipAsync(userId, tenantId);
        await userRoleRepo.AddAsync(new UserRoleDto(Guid.Empty, userId, sysRole.Data!.Id, tenantId));

        // Tenant-scoped role with its own policy/permission
        var tenantRole = await roleRepo.AddAsync(new RoleDto(Guid.Empty, "TenantRole", null, RoleType.Application, tenantId, false));
        var tenantPolicy = await policyRepo.AddAsync(new PolicyDto(Guid.Empty, "Tenant Policy", null, tenantId));
        await policyRepo.AssignPermissionAsync(tenantPolicy.Data!.Id, tenantPerm);
        await roleRepo.AssignPolicyAsync(tenantRole.Data!.Id, tenantPolicy.Data!.Id);
        await SeedMembershipAsync(userId, tenantId);
        await userRoleRepo.AddAsync(new UserRoleDto(Guid.Empty, userId, tenantRole.Data!.Id, tenantId));

        // Act
        var permissionService = CreatePermissionService(tenantId);
        var permissions = await permissionService.GetUserPermissionsAsync(userId);

        // Assert — both system and tenant permissions present
        permissions.Should().HaveCount(2);
        permissions.Should().Contain(p => p.StartsWith("sys.perm."));
        permissions.Should().Contain(p => p.StartsWith("tenant.perm."));
    }

    [Fact]
    public async Task GetUserPermissionsAsync_OnlySystemRoles_NoTenantScopedRoles_StillGetsPermissions()
    {
        // Arrange — user has only a system role (no application roles) in the tenant
        var tenantId = await SeedTenantAsync("Test Tenant", $"tenant-{Guid.NewGuid():N}");
        var userId = await SeedUserAsync($"ext-{Guid.NewGuid():N}", "sysonly@test.com");

        var permId = await SeedPermissionAsync($"global.access.{Guid.NewGuid():N}", "Global Access", "global");

        var roleRepo = CreateRoleRepository(tenantId);
        var policyRepo = CreatePolicyRepository(tenantId);
        var userRoleRepo = CreateUserRoleRepository(tenantId);

        // Only a system role — no application roles
        var sysRole = await roleRepo.AddAsync(new RoleDto(Guid.Empty, "GlobalAdmin", null, RoleType.System, tenantId, false));
        var policy = await policyRepo.AddAsync(new PolicyDto(Guid.Empty, "Global Policy", null, tenantId));
        await policyRepo.AssignPermissionAsync(policy.Data!.Id, permId);
        await roleRepo.AssignPolicyAsync(sysRole.Data!.Id, policy.Data!.Id);
        await SeedMembershipAsync(userId, tenantId);
        await userRoleRepo.AddAsync(new UserRoleDto(Guid.Empty, userId, sysRole.Data!.Id, tenantId));

        // Act — resolve permissions (user has no tenant-scoped roles)
        var permissionService = CreatePermissionService(tenantId);
        var permissions = await permissionService.GetUserPermissionsAsync(userId);

        // Assert — system role permissions still resolved
        permissions.Should().NotBeEmpty();
        permissions.Should().Contain(p => p.StartsWith("global.access."));
    }

    /// <summary>
    /// Creates a PermissionService with real repositories pointing at the test database.
    /// </summary>
    private PermissionService CreatePermissionService(Guid tenantId)
    {
        var tenantContext = CreateTenantContext(tenantId);
        var userRoleRepo = CreateUserRoleRepository(tenantId);
        var roleRepo = CreateRoleRepository(tenantId);
        var policyRepo = CreatePolicyRepository(tenantId);
        var cache = new MemoryCache(new MemoryCacheOptions());
        var options = Options.Create(new AuthOptions { PermissionCacheTtlMinutes = 15 });

        return TestPermissionServices.Create(DbContext, userRoleRepo, tenantId, cache);
    }
}

