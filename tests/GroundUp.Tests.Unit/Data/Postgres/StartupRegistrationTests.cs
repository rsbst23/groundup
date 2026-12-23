using FluentAssertions;
using GroundUp.Auth.Data.Postgres;
using GroundUp.Data.Abstractions;
using GroundUp.Data.Postgres;
using GroundUp.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace GroundUp.Tests.Unit.Data.Postgres;

/// <summary>
/// GU-104: the database steps of the startup are registered in the order they must run (migrations, then seeders, then
/// the setup token check), and the auth module adds its migrator. Hosted services start in registration order.
/// </summary>
public sealed class StartupRegistrationTests
{
    private const string ConnectionString = "Host=localhost;Database=unused;Username=u;Password=p";

    private sealed class AppContext : GroundUpDbContext
    {
        public AppContext(DbContextOptions<AppContext> options) : base(options) { }
    }

    private static List<Type?> HostedServices(IServiceCollection services)
        => services.Where(d => d.ServiceType == typeof(IHostedService)).Select(d => d.ImplementationType).ToList();

    [Fact]
    public void AddGroundUpPostgres_RegistersTheMigrationsBeforeTheSeeders()
    {
        var services = new ServiceCollection();

        services.AddGroundUpPostgres<AppContext>(ConnectionString);

        var hosted = HostedServices(services);
        hosted.Should().ContainInOrder(typeof(MigrationStartupHostedService), typeof(DataSeederRunner));
        hosted.Should().ContainSingle(t => t == typeof(MigrationStartupHostedService));
    }

    [Fact]
    public void AddGroundUpBootstrap_AfterThePostgresModule_ChecksTheTokenAfterTheMigrations_AndAddsNoSecondMigrationStep()
    {
        var services = new ServiceCollection();
        var configuration = new ConfigurationBuilder().Build();

        services.AddGroundUpPostgres<AppContext>(ConnectionString);
        services.AddGroundUpBootstrap(configuration);

        var hosted = HostedServices(services);
        hosted.Should().ContainInOrder(typeof(MigrationStartupHostedService), typeof(DataSeederRunner), typeof(GroundUp.Services.Bootstrap.BootstrapTokenStartupValidator));
        hosted.Count(t => t == typeof(MigrationStartupHostedService)).Should().Be(1);
    }

    [Fact]
    public void AddGroundUpAuthPostgres_AddsTheAuthMigrator_AfterTheAppsMigrator()
    {
        var services = new ServiceCollection();

        services.AddGroundUpPostgres<AppContext>(ConnectionString);
        services.AddGroundUpAuthPostgres(ConnectionString);

        var migrators = services.Where(d => d.ServiceType == typeof(IDatabaseMigrator)).ToList();
        migrators.Should().HaveCount(2);
        migrators[1].ImplementationType.Should().Be(typeof(AuthDatabaseMigrator));
    }
}