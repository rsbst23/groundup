using GroundUp.Auth.Core.Entities;
using GroundUp.Auth.Core.Enums;
using GroundUp.Auth.Data.Postgres;
using GroundUp.Auth.Repositories;
using GroundUp.Auth.Repositories.Scopes;
using GroundUp.Core.Abstractions;
using GroundUp.Core.Dtos.Scopes;
using GroundUp.Core.Scopes;
using GroundUp.Tests.Integration.Scopes;
using Microsoft.EntityFrameworkCore;
using NSubstitute;
using Testcontainers.PostgreSql;

namespace GroundUp.Tests.Integration.Auth.Repositories;

/// <summary>
/// Its own Postgres for the GU-105 task 6 repository tests: the built-in Admins (owned at System) show
/// up at every scope, so they cannot share a database with tests that expect empty lists. Levels:
/// System, Tenant and Workspace (no nesting, not inheriting). Tests build their own tenants and
/// workspaces with fresh ids.
/// </summary>
public sealed class ScopedRepositoriesFixture : IAsyncLifetime
{
    /// <summary>The Workspace level used by the tests.</summary>
    public static readonly ScopeLevelDto Workspace = new(
        new Guid("0195b000-0000-7000-8000-00000000a003"), "workspace", "Workspace", null, TestLevels.TenantId, false, false, 2);

    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder().WithImage("postgres:16-alpine").Build();

    /// <summary>The level ids, from a registry with System, Tenant and Workspace.</summary>
    public AuthScopeLevels Levels { get; } = new(CreateRegistry());

    /// <summary>The built-in SuperAdmin.</summary>
    public Guid SuperAdminId { get; private set; }

    /// <summary>The built-in TenantAdmin.</summary>
    public Guid TenantAdminId { get; private set; }

    /// <summary>The built-in Workspace Admin.</summary>
    public Guid WorkspaceAdminId { get; private set; }

    /// <inheritdoc />
    public async Task InitializeAsync()
    {
        await _postgres.StartAsync();
        await using var context = CreateContext();
        await context.Database.MigrateAsync();

        var (superAdmin, tenantAdmin) = TestLevels.BuiltInAdmins();
        var workspaceAdmin = new Role
        {
            Name = "Workspace Admin",
            RoleType = RoleType.Application,
            OwnerLevelId = TestLevels.SystemId,
            OwnerScopeId = ScopeIds.System,
            AssignableLevelId = Workspace.Id,
            IsBuiltIn = true
        };
        context.Roles.AddRange(superAdmin, tenantAdmin, workspaceAdmin);
        await context.SaveChangesAsync();
        SuperAdminId = superAdmin.Id;
        TenantAdminId = tenantAdmin.Id;
        WorkspaceAdminId = workspaceAdmin.Id;
    }

    /// <inheritdoc />
    public Task DisposeAsync() => _postgres.DisposeAsync().AsTask();

    /// <summary>A new context over the test database.</summary>
    public AuthDbContext CreateContext()
        => new(new DbContextOptionsBuilder<AuthDbContext>().UseNpgsql(_postgres.GetConnectionString()).Options);

    /// <summary>The role repository (the current tenant is not used by the scoped methods).</summary>
    public RoleRepository Roles(AuthDbContext context) => new(context, new NoTenant(), Levels);

    /// <summary>The policy repository.</summary>
    public PolicyRepository Policies(AuthDbContext context) => new(context, new NoTenant(), Levels);

    /// <summary>The assignment repository.</summary>
    public UserRoleRepository UserRoles(AuthDbContext context) => new(context, new NoTenant(), Levels);

    /// <summary>The membership repository.</summary>
    public MembershipRepository Memberships(AuthDbContext context) => new(context, new MembershipTreeQuery(context));

    // ── Scopes ───────────────────────────────────────────────────

    /// <summary>A tenant's scope.</summary>
    public static ScopeRef TenantScope(Guid tenantId) => new(TestLevels.TenantId, tenantId);

    /// <summary>A workspace's scope.</summary>
    public static ScopeRef WorkspaceScope(Guid workspaceId) => new(Workspace.Id, workspaceId);

    /// <summary>The System node.</summary>
    public static ScopeNode SystemNode() => new(new ScopeRef(TestLevels.SystemId, ScopeIds.System), ScopeLevelKeys.System, "System", null);

    /// <summary>A chain of tenants, most specific first, ending at System.</summary>
    public static ScopeChain TenantChain(params (Guid Id, string Name)[] tenants)
    {
        var nodes = new List<ScopeNode>();
        for (var i = 0; i < tenants.Length; i++)
        {
            var parent = i + 1 < tenants.Length
                ? TenantScope(tenants[i + 1].Id)
                : new ScopeRef(TestLevels.SystemId, ScopeIds.System);
            nodes.Add(new ScopeNode(TenantScope(tenants[i].Id), ScopeLevelKeys.Tenant, tenants[i].Name, parent));
        }

        nodes.Add(SystemNode());
        return new ScopeChain(nodes);
    }

    /// <summary>A workspace's chain: the workspace, then its tenant chain.</summary>
    public static ScopeChain WorkspaceChain(Guid workspaceId, string name, params (Guid Id, string Name)[] tenants)
    {
        var tenantChain = TenantChain(tenants);
        return new ScopeChain([
            new ScopeNode(WorkspaceScope(workspaceId), Workspace.Key, name, tenantChain.Scope.Scope),
            .. tenantChain.Nodes
        ]);
    }

    // ── Rows ─────────────────────────────────────────────────────

    /// <summary>A role owned at a scope and assignable at a level.</summary>
    public static Role RoleAt(ScopeRef owner, string name, Guid? assignableLevelId = null) => new()
    {
        Name = name,
        RoleType = RoleType.Application,
        OwnerLevelId = owner.LevelId,
        OwnerScopeId = owner.ScopeId,
        AssignableLevelId = assignableLevelId ?? owner.LevelId
    };

    /// <summary>A policy owned at a scope.</summary>
    public static Policy PolicyAt(ScopeRef owner, string name) => new()
    {
        Name = name,
        OwnerLevelId = owner.LevelId,
        OwnerScopeId = owner.ScopeId
    };

    /// <summary>A membership at a scope.</summary>
    public static Membership MemberAt(Guid userId, ScopeRef scope, MembershipStatus status = MembershipStatus.Active, Guid? parentId = null) => new()
    {
        UserId = userId,
        LevelId = scope.LevelId,
        ScopeId = scope.ScopeId,
        Status = status,
        ParentMembershipId = parentId
    };

    /// <summary>An assignment at a scope.</summary>
    public static UserRole AssignmentAt(Guid userId, Guid roleId, ScopeRef scope, RoleAssignmentSource source = RoleAssignmentSource.Manual) => new()
    {
        UserId = userId,
        RoleId = roleId,
        LevelId = scope.LevelId,
        ScopeId = scope.ScopeId,
        Source = source
    };

    /// <summary>Saves rows in one context.</summary>
    public async Task AddAsync(params object[] rows)
    {
        await using var context = CreateContext();
        context.AddRange(rows);
        await context.SaveChangesAsync();
    }

    /// <summary>Adds a user and returns its id.</summary>
    public async Task<Guid> AddUserAsync(string? externalUserId = null)
    {
        var user = new User { Email = $"{Guid.NewGuid():N}@example.com", DisplayName = "Someone", ExternalUserId = externalUserId, IsActive = true };
        await AddAsync(user);
        return user.Id;
    }

    private static IScopeLevelRegistry CreateRegistry()
    {
        var registry = Substitute.For<IScopeLevelRegistry>();
        IReadOnlyList<ScopeLevelDto> all = [TestLevels.System, TestLevels.Tenant, Workspace];
        registry.GetAllAsync(Arg.Any<CancellationToken>()).Returns(all);
        foreach (var level in all)
        {
            registry.GetAsync(level.Key, Arg.Any<CancellationToken>()).Returns(level);
            registry.GetAsync(level.Id, Arg.Any<CancellationToken>()).Returns(level);
        }

        return registry;
    }

    private sealed class NoTenant : ITenantContext
    {
        public Guid TenantId => Guid.Empty;
    }
}

/// <summary>The collection sharing <see cref="ScopedRepositoriesFixture"/>.</summary>
[CollectionDefinition("ScopedRepositories")]
public sealed class ScopedRepositoriesCollection : ICollectionFixture<ScopedRepositoriesFixture>
{
}
