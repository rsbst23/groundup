using GroundUp.Audit.Core;
using GroundUp.Core.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace GroundUp.Audit;

/// <summary>Deletes audit entries older than the retention once a day (GU-39); registered only when a retention is set.</summary>
public sealed class AuditRetentionSweeper : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromDays(1);
    private readonly IServiceScopeFactory _scopes;
    private readonly AuditOptions _options;
    private readonly TimeProvider _time;
    private readonly ILogger<AuditRetentionSweeper> _logger;

    /// <summary>Creates the sweeper.</summary>
    public AuditRetentionSweeper(IServiceScopeFactory scopes, IOptions<AuditOptions> options, TimeProvider time, ILogger<AuditRetentionSweeper> logger)
    {
        _scopes = scopes;
        _options = options.Value;
        _time = time;
        _logger = logger;
    }

    /// <summary>One sweep: deletes the entries older than the retention; returns how many.</summary>
    public async Task<int> SweepAsync(CancellationToken cancellationToken = default)
    {
        if (_options.Retention is not { } retention)
            return 0;
        await using var scope = _scopes.CreateAsyncScope();
        var repository = scope.ServiceProvider.GetRequiredService<IAuditRepository>();
        return await repository.DeleteBeforeAsync(_time.GetUtcNow().UtcDateTime - retention, cancellationToken);
    }

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            using (var run = BackgroundRun.Start(_logger, "Audit retention sweep"))
            {
                try
                {
                    var deleted = await SweepAsync(stoppingToken);
                    if (deleted > 0)
                        _logger.LogInformation("Deleted {Count} audit entries older than the retention", deleted);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    return;
                }
                catch (Exception ex)
                {
                    run.Fail(ex);
                    _logger.LogError(ex, "The audit retention sweep failed; it runs again tomorrow");
                }
            }
            try
            {
                await Task.Delay(Interval, _time, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }
}