using GroundUp.Auth.Core.Dtos;
using GroundUp.Auth.Core.Enums;
using GroundUp.Auth.Core.Permissions;
using GroundUp.Auth.Data.Postgres;
using GroundUp.Auth.Repositories;
using GroundUp.Core.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace GroundUp.Tests.Integration.Auth;

/// <summary>
/// Base test class for auth integration tests. Uses the shared
/// <see cref="AuthPostgresFixture"/> collection fixture for the Postgres container.
/// Provides helper methods to create repositories with a specific tenant context.
/// </summary>
public abstract class AuthIntegrationTestBase
{
    protected AuthDbContext DbContext;

    protected AuthIntegrationTestBase(AuthPostgresFixture fixture)
    {
        Fixture = fixture;
        DbContext = fixture.CreateContext();
    }

    /// <summary>The shared Postgres fixture; use it to create a separate context for verification reads.</summary>
    protected AuthPostgresFixture Fixture { get; }

    /// <summary>
    /// Deletes every auth flow state row. For tests that assert on table-wide counts (sweeper and
    /// bulk operations): the classes in this collection share one database and run serially, so
    /// clearing before each test removes rows left by other tests.
    /// </summary>
    protected Task ClearAuthFlowStatesAsync() => DbContext.AuthFlowStates.ExecuteDeleteAsync();

    /// <summary>
    /// Creates a mock ITenantContext that returns the specified tenant ID.
    /// </summary>
    protected ITenantContext CreateTenantContext(Guid tenantId) => new FakeTenantContext(tenantId);

    /// <summary>
    /// Creates a RoleRepository scoped to the specified tenant.
    /// </summary>
    protected RoleRepository CreateRoleRepository(Guid tenantId) =>
        new(DbContext, CreateTenantContext(tenantId), GroundUp.Tests.Integration.Scopes.TestLevels.Auth);

    /// <summary>
    /// Creates a PolicyRepository scoped to the specified tenant.
    /// </summary>
    protected PolicyRepository CreatePolicyRepository(Guid tenantId) =>
        new(DbContext, CreateTenantContext(tenantId), GroundUp.Tests.Integration.Scopes.TestLevels.Auth);

    /// <summary>
    /// Creates a UserTenantRepository scoped to the specified tenant.
    /// </summary>
    protected UserTenantRepository CreateUserTenantRepository(Guid tenantId) =>
        new(DbContext, CreateTenantContext(tenantId), GroundUp.Tests.Integration.Scopes.TestLevels.Auth);

    /// <summary>
    /// Creates a UserRoleRepository scoped to the specified tenant.
    /// </summary>
    protected UserRoleRepository CreateUserRoleRepository(Guid tenantId) =>
        new(DbContext, CreateTenantContext(tenantId), GroundUp.Tests.Integration.Scopes.TestLevels.Auth);

    /// <summary>
    /// Creates a TenantRepository scoped to the specified tenant.
    /// </summary>
    protected TenantRepository CreateTenantRepository(Guid tenantId) =>
        new(DbContext, CreateTenantContext(tenantId));

    /// <summary>
    /// Creates a UserRepository (no tenant scoping — users are global).
    /// </summary>
    protected UserRepository CreateUserRepository() => new(DbContext);

    /// <summary>
    /// Creates a PermissionRepository (no tenant scoping — permissions are global).
    /// </summary>
    protected PermissionRepository CreatePermissionRepository() => new(DbContext, TestPermissionCatalog());

    /// <summary>The permission definitions the test host registers: the framework's, and its one System-only key.</summary>
    protected static PermissionCatalog TestPermissionCatalog()
        => new([new AuthPermissionDefinitions(), new SettingsPermissionDefinitions(), new GroundUp.Tests.Host.Permissions.TestHostPermissions()]);

    /// <summary>
    /// Seeds a tenant directly into the database and returns its ID.
    /// </summary>
    protected async Task<Guid> SeedTenantAsync(
        string name,
        string slug,
        Guid? parentTenantId = null,
        TenantType tenantType = TenantType.Standard,
        OnboardingMode onboardingMode = OnboardingMode.InviteOnly)
    {
        var tenant = new GroundUp.Auth.Core.Entities.Tenant
        {
            Name = name,
            Slug = slug,
            TenantType = tenantType,
            OnboardingMode = onboardingMode,
            ParentTenantId = parentTenantId,
            IsActive = true
        };
        DbContext.Tenants.Add(tenant);
        await DbContext.SaveChangesAsync();
        return tenant.Id;
    }

    /// <summary>
    /// Seeds a user directly into the database and returns its ID.
    /// </summary>
    protected async Task<Guid> SeedUserAsync(
        string externalUserId,
        string email,
        string displayName = "Test User",
        string? realmName = null)
    {
        var user = new GroundUp.Auth.Core.Entities.User
        {
            ExternalUserId = externalUserId,
            Email = email,
            DisplayName = displayName,
            IsActive = true,
            RealmName = realmName
        };
        DbContext.Users.Add(user);
        await DbContext.SaveChangesAsync();
        return user.Id;
    }

    /// <summary>
    /// Seeds a membership directly into the database and returns its ID, or returns the existing
    /// membership's ID. Role lookups only return roles held through an Active membership, so tests
    /// that assign roles seed one first.
    /// </summary>
    protected async Task<Guid> SeedMembershipAsync(
        Guid userId,
        Guid tenantId,
        MembershipStatus status = MembershipStatus.Active)
    {
        return await SeedMembershipCoreAsync(userId, tenantId, status);
    }

    /// <summary>
    /// The id of a built-in level Admin (GU-105): System Admin when <paramref name="system"/>, else
    /// Tenant Admin. Created as <c>LevelAdminSeeder</c> would when the shared database has none yet.
    /// </summary>
    protected async Task<Guid> EnsureBuiltInAdminAsync(bool system)
    {
        var assignableLevelId = system ? GroundUp.Tests.Integration.Scopes.TestLevels.SystemId : GroundUp.Tests.Integration.Scopes.TestLevels.TenantId;
        var existing = await DbContext.Roles
            .Where(r => r.IsBuiltIn && r.AssignableLevelId == assignableLevelId)
            .Select(r => (Guid?)r.Id)
            .FirstOrDefaultAsync();
        if (existing is not null)
        {
            return existing.Value;
        }

        var (systemAdmin, tenantAdmin) = GroundUp.Tests.Integration.Scopes.TestLevels.BuiltInAdmins();
        var role = system ? systemAdmin : tenantAdmin;
        DbContext.Roles.Add(role);
        await DbContext.SaveChangesAsync();
        return role.Id;
    }

    /// <summary>Makes the user a System Admin: an Active System membership and the built-in role there.</summary>
    protected async Task SeedSystemAdminAsync(Guid userId)
    {
        var roleId = await EnsureBuiltInAdminAsync(system: true);
        await SeedMembershipAsync(userId, GroundUp.Core.Scopes.ScopeIds.System);
        DbContext.UserRoles.Add(GroundUp.Tests.Integration.Scopes.TestLevels.Assignment(userId, roleId, GroundUp.Core.Scopes.ScopeIds.System));
        await DbContext.SaveChangesAsync();
    }

    private async Task<Guid> SeedMembershipCoreAsync(Guid userId, Guid tenantId, MembershipStatus status)
    {
        // One membership per user and tenant: reuse an existing one (tests call this before each role)
        var existingId = await DbContext.Memberships
            .Where(ut => ut.UserId == userId && ut.ScopeId == tenantId)
            .Select(ut => (Guid?)ut.Id)
            .FirstOrDefaultAsync();
        if (existingId is not null)
        {
            return existingId.Value;
        }

        var membership = GroundUp.Tests.Integration.Scopes.TestLevels.Membership(
            userId, tenantId, status, status == MembershipStatus.Pending ? null : $"ext-{Guid.NewGuid():N}");
        DbContext.Memberships.Add(membership);
        await DbContext.SaveChangesAsync();
        return membership.Id;
    }

    /// <summary>
    /// Seeds a pending user (no identity-provider id yet) and returns its ID.
    /// </summary>
    protected async Task<Guid> SeedPendingUserAsync(string email)
    {
        var user = new GroundUp.Auth.Core.Entities.User
        {
            ExternalUserId = null,
            Email = email,
            DisplayName = email,
            IsActive = true
        };
        DbContext.Users.Add(user);
        await DbContext.SaveChangesAsync();
        return user.Id;
    }

    /// <summary>
    /// Returns the ID of the permission with this key, creating it if it does not exist yet.
    /// Permission keys are globally unique and the test classes in this collection share one
    /// database, so a key seeded by an earlier test is reused rather than inserted again.
    /// </summary>
    protected async Task<Guid> SeedPermissionAsync(string key, string name, string module)
    {
        var existingId = await DbContext.Permissions
            .Where(p => p.Key == key)
            .Select(p => (Guid?)p.Id)
            .FirstOrDefaultAsync();
        if (existingId is not null)
        {
            return existingId.Value;
        }

        var permission = new GroundUp.Auth.Core.Entities.Permission
        {
            Key = key,
            Name = name,
            Module = module
        };
        DbContext.Permissions.Add(permission);
        await DbContext.SaveChangesAsync();
        return permission.Id;
    }

    /// <summary>
    /// Simple ITenantContext implementation for testing.
    /// </summary>
    private sealed class FakeTenantContext(Guid tenantId) : ITenantContext
    {
        public Guid TenantId => tenantId;
    }
}
