using GroundUp.Auth.Data.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace GroundUp.Auth.Services;

/// <summary>
/// Logs a warning at startup for each organization whose slug is reserved (GU-117), for example one
/// created before the application reserved the word. Its addresses collide with a page, so an
/// administrator should rename it; nothing is changed automatically. One query. A database that cannot
/// be read yet (not migrated) only logs that the check was skipped.
/// </summary>
public sealed class ReservedSlugStartupCheck : IHostedService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ReservedSlugs _reserved;
    private readonly ILogger<ReservedSlugStartupCheck> _logger;

    /// <summary>Initializes a new instance of the <see cref="ReservedSlugStartupCheck"/> class.</summary>
    public ReservedSlugStartupCheck(IServiceScopeFactory scopeFactory, ReservedSlugs reserved, ILogger<ReservedSlugStartupCheck> logger)
    {
        _scopeFactory = scopeFactory;
        _reserved = reserved;
        _logger = logger;
    }

    /// <inheritdoc />
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = _scopeFactory.CreateAsyncScope();
            var tenants = scope.ServiceProvider.GetRequiredService<ITenantRepository>();
            var found = await tenants.GetBySlugsBypassFilterAsync(_reserved.All, cancellationToken);
            foreach (var tenant in found.Data ?? [])
            {
                _logger.LogWarning(
                    "Organization {TenantId} has the reserved slug {Slug}: its addresses collide with a page of the application",
                    tenant.Id, tenant.Slug);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Startup must not fail because the database is not ready; the check runs again on the next start
            _logger.LogInformation(ex, "The reserved slug check was skipped: the organizations could not be read");
        }
    }

    /// <inheritdoc />
    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
