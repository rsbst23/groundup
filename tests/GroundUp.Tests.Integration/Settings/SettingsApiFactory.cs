using GroundUp.Core.Abstractions;
using GroundUp.Core.Dtos.Scopes;
using GroundUp.Core.Entities.Scopes;
using GroundUp.Core.Models;
using GroundUp.Data.Abstractions;
using GroundUp.Tests.Host.Data;
using GroundUp.Services.Scopes;
using Microsoft.EntityFrameworkCore;
using GroundUp.Tests.Common.Fixtures;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace GroundUp.Tests.Integration.Settings;

/// <summary>
/// WebApplicationFactory for settings integration tests. Uses the Sample app
/// as the entry point with Testcontainers Postgres. Registers a
/// <see cref="TestScopeChainProvider"/> that returns a configurable scope chain
/// for testing cascading resolution. Disables settings caching so that each
/// read goes to the database (avoids stale cache issues in tests).
/// </summary>
public sealed class SettingsApiFactory : GroundUpWebApplicationFactory<GroundUp.Tests.Host.Program, HostDbContext>
{
    /// <summary>
    /// The scope chain that will be returned by the test scope chain provider.
    /// Tests can set this before making requests to simulate different scope contexts.
    /// </summary>
    public static List<SettingScopeEntry> TestScopeChain { get; set; } = new();

    /// <summary>
    /// Runs the level sync (<see cref="ScopeLevelSeeder"/>). The host starts before the factory migrates
    /// the database, so the seeders that ran at startup found no tables; tests that need the registered
    /// levels call this first. Idempotent.
    /// </summary>
    public async Task SyncLevelsAsync()
    {
        using var scope = Services.CreateScope();
        var seeder = scope.ServiceProvider.GetServices<IDataSeeder>().OfType<ScopeLevelSeeder>().Single();
        await seeder.SeedAsync();
    }

    /// <summary>
    /// A registered level (for example <c>system</c> or <c>tenant</c>), synced first. Tests isolate
    /// themselves with unique setting keys, so they share the real levels.
    /// </summary>
    /// <param name="key">The level key.</param>
    public async Task<ScopeLevelDto> GetLevelAsync(string key)
    {
        await SyncLevelsAsync();
        using var scope = Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<HostDbContext>();
        var level = await db.Set<ScopeLevel>().AsNoTracking().SingleAsync(l => l.Key == key);
        return new ScopeLevelDto(
            level.Id, level.Key, level.Name, level.Description, level.ParentLevelId,
            level.InheritsRoles, level.AllowsNesting, level.DisplayOrder);
    }

    /// <inheritdoc />
    protected override void ConfigureTestServices(IServiceCollection services)
    {
        // Replace the default scope chain provider with a test-controllable one
        services.RemoveAll<IScopeChainProvider>();
        services.AddScoped<IScopeChainProvider, TestScopeChainProvider>();

        // Settings authorization is on (GU-77). These tests cover settings behavior, so every
        // request runs as a SuperAdmin.
        services.RemoveAll<ICurrentUser>();
        services.AddScoped<ICurrentUser, SettingsTestIdentity>();
        services.RemoveAll<GroundUp.Auth.Services.IPermissionService>();
        services.AddScoped<GroundUp.Auth.Services.IPermissionService, SettingsTestGrantAllPermissions>();
        // The scopes in these tests are made-up ids (no tenant rows), so the scope-chain rules of the
        // settings authorizer (GU-91) cannot apply; SettingsAuthorizationIntegrationTests cover them
        services.RemoveAll<ISettingsAuthorizer>();
        services.AddScoped<ISettingsAuthorizer, GroundUp.Services.Settings.AllowAllSettingsAuthorizer>();
        // For the same reason every scope "exists" here, so writes pass the scope-fits-level check (GU-91)
        services.RemoveAll<IScopeChainService>();
        services.AddScoped<IScopeChainService, AnyScopeChainService>();

        // Disable caching for integration tests to avoid stale cache issues
        // (the event-based invalidation requires scoped handler resolution which
        // doesn't work with the singleton event bus in test environments)
        services.Configure<SettingsCacheOptions>(options =>
        {
            options.CacheDuration = TimeSpan.Zero;
        });
    }
}

/// <summary>
/// Test scope chain provider that returns the scope chain configured on
/// <see cref="SettingsApiFactory.TestScopeChain"/>. This allows integration tests
/// to control the scope chain without needing a real tenant context.
/// </summary>
internal sealed class TestScopeChainProvider : IScopeChainProvider
{
    public Task<IReadOnlyList<SettingScopeEntry>> GetScopeChainAsync(
        CancellationToken cancellationToken = default)
    {
        IReadOnlyList<SettingScopeEntry> chain = SettingsApiFactory.TestScopeChain;
        return Task.FromResult(chain);
    }
}

/// <summary>
/// xUnit collection definition that shares a single <see cref="SettingsApiFactory"/>
/// across all settings integration test classes.
/// </summary>
[CollectionDefinition("SettingsApi")]
public sealed class SettingsApiCollection : ICollectionFixture<SettingsApiFactory>
{
}

/// <summary>A chain service that knows every scope (a chain of the scope alone), for tests with made-up scope ids.</summary>
internal sealed class AnyScopeChainService : IScopeChainService
{
    public Task<GroundUp.Core.Scopes.ScopeChain?> GetChainAsync(GroundUp.Core.Scopes.ScopeRef scope, CancellationToken cancellationToken = default)
        => Task.FromResult<GroundUp.Core.Scopes.ScopeChain?>(new GroundUp.Core.Scopes.ScopeChain(
            [new GroundUp.Core.Scopes.ScopeNode(scope, "test", "Test scope", null)]));

    public void Evict(GroundUp.Core.Scopes.ScopeRef scope)
    {
    }
}
