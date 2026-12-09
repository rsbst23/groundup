using GroundUp.Auth.Core.Entities;
using GroundUp.Auth.Core.Enums;
using GroundUp.Auth.Repositories.Scopes;
using GroundUp.Core.Abstractions;
using GroundUp.Core.Dtos.Scopes;
using GroundUp.Core.Entities.Scopes;
using GroundUp.Core.Scopes;
using Microsoft.EntityFrameworkCore;

namespace GroundUp.Tests.Integration.Scopes;

/// <summary>
/// Fixed System and Tenant level ids for integration tests (GU-105), and builders for the scoped auth
/// rows in tenant terms. Hosted fixtures insert the two levels with these ids before the host starts
/// (<see cref="EnsureAsync"/>), so rows written by tests and by the app agree; repositories built
/// directly use <see cref="Auth"/>.
/// </summary>
public static class TestLevels
{
    /// <summary>The System level id used by the tests.</summary>
    public static readonly Guid SystemId = new("0195b000-0000-7000-8000-00000000a001");

    /// <summary>The Tenant level id used by the tests.</summary>
    public static readonly Guid TenantId = new("0195b000-0000-7000-8000-00000000a002");

    /// <summary>The System level.</summary>
    public static readonly ScopeLevelDto System = new(SystemId, ScopeLevelKeys.System, "System", null, null, false, false, 0);

    /// <summary>The Tenant level.</summary>
    public static readonly ScopeLevelDto Tenant = new(TenantId, ScopeLevelKeys.Tenant, "Tenant", null, SystemId, true, true, 1);

    /// <summary>A registry with the System and Tenant levels, for code built without a host.</summary>
    public static IScopeLevelRegistry Registry { get; } = new FixedRegistry([System, Tenant]);

    /// <summary>A registry like <see cref="Registry"/> whose Tenant level has another membership rule.</summary>
    /// <param name="tenantRule">The Tenant level's membership rule.</param>
    public static IScopeLevelRegistry RegistryWith(MembershipRule tenantRule)
        => new FixedRegistry([System, Tenant with { MembershipRule = tenantRule }]);

    /// <summary>The auth repositories' level ids, for repositories built without a host.</summary>
    public static AuthScopeLevels Auth { get; } = new(Registry);

    /// <summary>The level of a scope id: System for <see cref="ScopeIds.System"/>, else Tenant.</summary>
    public static Guid LevelOf(Guid scopeId) => scopeId == ScopeIds.System ? SystemId : TenantId;

    /// <summary>A membership at a tenant (or at System for <see cref="ScopeIds.System"/>).</summary>
    public static Membership Membership(
        Guid userId, Guid tenantId, MembershipStatus status = MembershipStatus.Active, string? externalUserId = null)
        => new()
        {
            UserId = userId,
            LevelId = LevelOf(tenantId),
            ScopeId = tenantId,
            Status = status,
            ExternalUserId = externalUserId
        };

    /// <summary>An assignment at a tenant (or at System for <see cref="ScopeIds.System"/>).</summary>
    public static UserRole Assignment(
        Guid userId, Guid roleId, Guid tenantId, RoleAssignmentSource source = RoleAssignmentSource.Manual)
        => new()
        {
            UserId = userId,
            RoleId = roleId,
            LevelId = LevelOf(tenantId),
            ScopeId = tenantId,
            Source = source
        };

    /// <summary>A role owned at a tenant and assignable there.</summary>
    public static Role Role(Guid tenantId, string name, string? description = null, RoleType roleType = RoleType.Application)
        => new()
        {
            Name = name,
            Description = description,
            RoleType = roleType,
            OwnerLevelId = TenantId,
            OwnerScopeId = tenantId,
            AssignableLevelId = TenantId
        };

    /// <summary>A policy owned at a tenant.</summary>
    public static Policy Policy(Guid tenantId, string name, string? description = null)
        => new()
        {
            Name = name,
            Description = description,
            OwnerLevelId = TenantId,
            OwnerScopeId = tenantId
        };

    /// <summary>
    /// The built-in level Admins, as <c>LevelAdminSeeder</c> creates them for the System and Tenant
    /// levels (owned at System). Returns the SuperAdmin and TenantAdmin.
    /// </summary>
    public static (Role SuperAdmin, Role TenantAdmin) BuiltInAdmins() =>
    (
        new Role
        {
            Name = GroundUp.Auth.Core.AuthRoleNames.SystemAdmin,
            RoleType = RoleType.System,
            OwnerLevelId = SystemId,
            OwnerScopeId = ScopeIds.System,
            AssignableLevelId = SystemId,
            IsBuiltIn = true
        },
        new Role
        {
            Name = GroundUp.Auth.Core.AuthRoleNames.TenantAdmin,
            RoleType = RoleType.Application,
            OwnerLevelId = SystemId,
            OwnerScopeId = ScopeIds.System,
            AssignableLevelId = TenantId,
            IsBuiltIn = true
        });

    /// <summary>
    /// Inserts the System and Tenant levels with the fixed ids when they are missing. Run before the
    /// host starts: the app's scope level seeder then keeps these ids (it syncs by key).
    /// </summary>
    /// <param name="context">A context over the app's database (where <c>ScopeLevels</c> lives).</param>
    public static async Task EnsureAsync(DbContext context)
    {
        var levels = context.Set<ScopeLevel>();
        if (!await levels.AnyAsync(l => l.Key == ScopeLevelKeys.System))
        {
            levels.Add(new ScopeLevel { Id = SystemId, Key = ScopeLevelKeys.System, Name = "System", DisplayOrder = 0, CreatedAt = DateTime.UtcNow });
            await context.SaveChangesAsync();
        }

        if (!await levels.AnyAsync(l => l.Key == ScopeLevelKeys.Tenant))
        {
            levels.Add(new ScopeLevel
            {
                Id = TenantId,
                Key = ScopeLevelKeys.Tenant,
                Name = "Tenant",
                ParentLevelId = SystemId,
                InheritsRoles = true,
                AllowsNesting = true,
                DisplayOrder = 1,
                CreatedAt = DateTime.UtcNow
            });
            await context.SaveChangesAsync();
        }
    }

    private sealed class FixedRegistry : IScopeLevelRegistry
    {
        private readonly IReadOnlyList<ScopeLevelDto> _levels;

        public FixedRegistry(IReadOnlyList<ScopeLevelDto> levels) => _levels = levels;

        public Task<IReadOnlyList<ScopeLevelDto>> GetAllAsync(CancellationToken cancellationToken = default)
            => Task.FromResult(_levels);

        public Task<ScopeLevelDto?> GetAsync(string key, CancellationToken cancellationToken = default)
            => Task.FromResult(_levels.FirstOrDefault(l => l.Key == key));

        public Task<ScopeLevelDto?> GetAsync(Guid levelId, CancellationToken cancellationToken = default)
            => Task.FromResult(_levels.FirstOrDefault(l => l.Id == levelId));

        public void Invalidate()
        {
        }
    }
}
