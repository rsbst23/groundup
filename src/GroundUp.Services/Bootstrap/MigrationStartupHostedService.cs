using GroundUp.Core.Diagnostics;
using GroundUp.Data.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace GroundUp.Services.Bootstrap;

/// <summary>
/// Runs database migrations during host startup BEFORE the application accepts traffic.
/// Registered as IHostedService; StartAsync awaits <see cref="IDatabaseMigrator.MigrateAsync"/> to completion.
/// The database provider (for example <c>AddGroundUpPostgres</c>) registers the app's migrator; a module with a context
/// of its own registers another (GU-39: the audit module). All run, in registration order (the app's first when it is
/// registered first); none is an error, as before.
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
                await migrator.MigrateAsync(cancellationToken);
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
