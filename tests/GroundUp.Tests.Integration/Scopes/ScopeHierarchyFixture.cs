using GroundUp.Auth.Core.Entities;
using GroundUp.Auth.Core.Enums;
using GroundUp.Auth.Data.Postgres;
using GroundUp.Core.Abstractions;
using GroundUp.Core.Scopes;
using GroundUp.Data.Abstractions;
using GroundUp.Data.Postgres;
using GroundUp.Repositories.Scopes;
using ProjectTracker.Api.Data;
using ProjectTracker.Api.Entities;
using ProjectTracker.Api.Scopes;
using GroundUp.Services.Scopes;
using GroundUp.Tests.Integration.Auth.QueryCounts;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Testcontainers.PostgreSql;

namespace GroundUp.Tests.Integration.Scopes;

/// <summary>
/// Its own Postgres with the auth and sample schemas, for the GU-105 hierarchy tests. Seeds, once:
/// <list type="bullet">
///   <item>tenants five deep: Top → Level1 → Level2 → Level3 → Leaf, plus <see cref="SiblingCount"/> siblings of Level1;</item>
///   <item>a soft-deleted tenant Gone under Top, with a child UnderGone;</item>
///   <item><see cref="WorkspaceCount"/> workspaces under Leaf, and one workspace whose tenant does not exist;</item>
///   <item>the System, Tenant and Workspace levels, synced.</item>
/// </list>
/// </summary>
public sealed class ScopeHierarchyFixture : IAsyncLifetime
{
    public const int SiblingCount = 995;
    public const int WorkspaceCount = 10_000;

    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder().WithImage("postgres:16-alpine").Build();

    public string ConnectionString { get; private set; } = null!;

    public Guid Top { get; private set; }
    public Guid Level1 { get; private set; }
    public Guid Leaf { get; private set; }
    public IReadOnlyList<Guid> LeafChain { get; private set; } = [];
    public Guid Gone { get; private set; }
    public Guid UnderGone { get; private set; }
    public Guid Workspace { get; private set; }
    public Guid OrphanWorkspace { get; private set; }

    /// <summary>The registered levels, loaded from the table (shared by every service the tests build).</summary>
    public IScopeLevelRegistry Levels { get; private set; } = null!;

    public async Task InitializeAsync()
    {
        await _postgres.StartAsync();
        ConnectionString = _postgres.GetConnectionString();

        await using (var auth = CreateAuthContext())
        {
            await auth.Database.MigrateAsync();
        }

        await using (var sample = CreateSampleContext())
        {
            await sample.Database.MigrateAsync();
            var options = new ScopeLevelOptions();
            options.ApplicationLevels.Add(new ScopeLevelDefinition(WorkspaceScopeHierarchy.Key, "Workspace", ScopeLevelKeys.Tenant, false, false, 0));
            await new ScopeLevelRepository(sample, new PostgresUniqueConstraintDetector()).SyncAsync(options.GetDefinitions());
        }

        await SeedAsync();

        var services = new ServiceCollection();
        services.AddScoped<IScopeLevelRepository>(_ => new ScopeLevelRepository(CreateSampleContext(), new PostgresUniqueConstraintDetector()));
        Levels = new ScopeLevelRegistry(services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>());
        await Levels.GetAllAsync();
    }

    public Task DisposeAsync() => _postgres.DisposeAsync().AsTask();

    public AuthDbContext CreateAuthContext(CountingCommandInterceptor? counter = null)
    {
        var builder = new DbContextOptionsBuilder<AuthDbContext>().UseNpgsql(ConnectionString);
        if (counter is not null)
        {
            builder.AddInterceptors(counter);
        }

        return new AuthDbContext(builder.Options);
    }

    public ProjectTrackerDbContext CreateSampleContext(CountingCommandInterceptor? counter = null)
    {
        var builder = new DbContextOptionsBuilder<ProjectTrackerDbContext>().UseNpgsql(ConnectionString);
        if (counter is not null)
        {
            builder.AddInterceptors(counter);
        }

        return new ProjectTrackerDbContext(builder.Options);
    }

    public async Task<Guid> LevelIdAsync(string key) => (await Levels.GetAsync(key))!.Id;

    private async Task SeedAsync()
    {
        await using var auth = CreateAuthContext();

        Tenant NewTenant(string name, Tenant? parent) => new()
        {
            Name = name,
            Slug = $"sh-{name.ToLowerInvariant()}-{Guid.NewGuid():N}",
            Parent = parent,
            TenantType = TenantType.Standard,
            OnboardingMode = OnboardingMode.InviteOnly,
            IsActive = true
        };

        var top = NewTenant("Top", null);
        var level1 = NewTenant("Level1", top);
        var level2 = NewTenant("Level2", level1);
        var level3 = NewTenant("Level3", level2);
        var leaf = NewTenant("Leaf", level3);
        var gone = NewTenant("Gone", top);
        var underGone = NewTenant("UnderGone", gone);
        auth.Tenants.AddRange(top, level1, level2, level3, leaf, gone, underGone);
        auth.Tenants.AddRange(Enumerable.Range(0, SiblingCount).Select(i => NewTenant($"Sibling{i:D4}", top)));
        await auth.SaveChangesAsync();

        // Soft delete through the interceptor-free context: set the flag directly
        gone.IsDeleted = true;
        gone.DeletedAt = DateTime.UtcNow;
        await auth.SaveChangesAsync();

        Top = top.Id;
        Level1 = level1.Id;
        Leaf = leaf.Id;
        LeafChain = [leaf.Id, level3.Id, level2.Id, level1.Id, top.Id];
        Gone = gone.Id;
        UnderGone = underGone.Id;

        await using var sample = CreateSampleContext();
        var workspaces = Enumerable.Range(0, WorkspaceCount)
            .Select(i => new Workspace { Name = $"Case {i:D5}", TenantId = leaf.Id, CreatedAt = DateTime.UtcNow })
            .ToList();
        var orphan = new Workspace { Name = "Orphan", TenantId = Guid.NewGuid(), CreatedAt = DateTime.UtcNow };
        sample.Workspaces.AddRange(workspaces);
        sample.Workspaces.Add(orphan);
        await sample.SaveChangesAsync();

        Workspace = workspaces[1042].Id;
        OrphanWorkspace = orphan.Id;
    }
}

/// <summary>xUnit collection for the hierarchy tests (their own container).</summary>
[CollectionDefinition("ScopeHierarchy")]
public sealed class ScopeHierarchyCollection : ICollectionFixture<ScopeHierarchyFixture>
{
}
