using GroundUp.Core.Diagnostics;
using GroundUp.Data.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace GroundUp.Data.Postgres;

/// <summary>
/// Runs database migrations during host startup BEFORE the application accepts traffic, and before the data seeders:
/// <c>AddGroundUpPostgres</c> registers it ahead of <see cref="DataSeederRunner"/>, and hosted services start in
/// registration order. StartAsync awaits every <see cref="IDatabaseMigrator"/> to completion, in registration order:
/// the app's (from <c>AddGroundUpPostgres</c>) and each module's with a context of its own (the auth module, GU-104;
/// the audit module, GU-39). Each is logged; a failure stops the startup with the migrator's name.
/// </summary>
public sealed class MigrationStartupHostedService : IHostedService
{
    private readonly IServiceProvider _serviceProvider;
    private readonly ILogger<MigrationStartupHostedService> _logger;

    public MigrationStartupHostedService(IServiceProvider serviceProvider, ILogger<MigrationStartupHostedService> logger)
    {
        _serviceProvider = serviceProvider;
        _logger = logger;
    }

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        // GU-123: a background run of its own; a failure still stops the startup, with the span marked
        using var run = BackgroundRun.Start(_logger, "Database migration");
        _logger.LogInformation("Applying database migrations...");
        try
        {
            using var scope = _serviceProvider.CreateScope();
            var migrators = scope.ServiceProvider.GetServices<IDatabaseMigrator>().ToList();
            if (migrators.Count == 0)
                throw new InvalidOperationException("No database migrator is registered: register the app's database with AddGroundUpPostgres<TContext>().");
            foreach (var migrator in migrators)
            {
                var name = migrator.GetType().Name;
                _logger.LogInformation("Applying the migrations of {Migrator}", name);
                try
                {
                    await migrator.MigrateAsync(cancellationToken);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    throw new InvalidOperationException($"The database migrations of {name} failed: {ex.Message}", ex);
                }
            }
        }
        catch (Exception ex)
        {
            run.Fail(ex);
            throw;
        }

        _logger.LogInformation("Database migrations complete.");
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}