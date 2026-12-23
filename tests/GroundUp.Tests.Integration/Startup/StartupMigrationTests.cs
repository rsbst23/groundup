using FluentAssertions;
using GroundUp.Auth.Data.Postgres;
using GroundUp.Data.Postgres;
using GroundUp.Tests.Common.Fixtures;
using GroundUp.Tests.Host.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace GroundUp.Tests.Integration.Startup;

/// <summary>
/// GU-104: the test host started on an empty database, as an application starts: the startup migration applies the
/// app's and the auth module's schemas, then the seeders fill them (the auth permissions and built-in roles), with no
/// manual migration. Running the startup again changes nothing.
/// </summary>
public sealed class StartupMigrationTests : IClassFixture<StartupMigrationTests.EmptyDatabaseFactory>
{
    private readonly EmptyDatabaseFactory _factory;

    public StartupMigrationTests(EmptyDatabaseFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task Startup_OnAnEmptyDatabase_MigratesTheAuthSchema_ThenSeedsIt()
    {
        using var scope = _factory.Services.CreateScope();
        var auth = scope.ServiceProvider.GetRequiredService<AuthDbContext>();
        var app = scope.ServiceProvider.GetRequiredService<HostDbContext>();

        (await auth.Database.GetPendingMigrationsAsync()).Should().BeEmpty("the startup applied every auth migration");
        (await auth.Database.GetAppliedMigrationsAsync()).Should().NotBeEmpty();
        (await app.Database.GetPendingMigrationsAsync()).Should().BeEmpty();
        // The seeders ran after the migrations: they found the auth tables
        (await auth.Permissions.CountAsync()).Should().BeGreaterThan(0);
        (await auth.Roles.CountAsync(r => r.IsBuiltIn)).Should().BeGreaterThan(0);
    }

    [Fact]
    public async Task Startup_AgainOnAMigratedDatabase_ChangesNothing()
    {
        int permissions, roles;
        using (var before = _factory.Services.CreateScope())
        {
            var auth = before.ServiceProvider.GetRequiredService<AuthDbContext>();
            permissions = await auth.Permissions.CountAsync();
            roles = await auth.Roles.CountAsync();
        }

        // The startup's database steps, as a restart runs them
        foreach (var step in _factory.Services.GetServices<IHostedService>().Where(s => s is MigrationStartupHostedService or DataSeederRunner))
        {
            await step.StartAsync(CancellationToken.None);
        }

        using var after = _factory.Services.CreateScope();
        var again = after.ServiceProvider.GetRequiredService<AuthDbContext>();
        (await again.Permissions.CountAsync()).Should().Be(permissions);
        (await again.Roles.CountAsync()).Should().Be(roles);
    }

    /// <summary>The test host on a new, empty container; its startup does all the migrating.</summary>
    public sealed class EmptyDatabaseFactory : GroundUpWebApplicationFactory<GroundUp.Tests.Host.Program, HostDbContext>
    {
    }
}