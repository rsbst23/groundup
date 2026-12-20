using GroundUp.Auth.Services.Configuration;
using GroundUp.Core.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace GroundUp.Auth.Services.Enterprise;

/// <summary>
/// Background service for enterprise organizations (GU-69, design §9 and §9a): every
/// <see cref="AuthOptions.EnterpriseSweepIntervalMinutes"/> it removes organizations left in Provisioning longer than
/// <see cref="AuthOptions.EnterpriseProvisioningTimeoutMinutes"/>, with their realms, and closes registration where a first
/// admin accepted but closing it failed (GU-69 part 2); every
/// <see cref="AuthOptions.EnterpriseRealmCheckIntervalHours"/> it also brings every realm in step with the settings.
/// Does nothing while the provisioning credential is not configured. Multi-instance safe: every step is idempotent.
/// </summary>
public sealed class EnterpriseProvisioningSweeper : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IOptionsMonitor<AuthOptions> _options;
    private readonly ILogger<EnterpriseProvisioningSweeper> _logger;
    private DateTime _lastRealmCheck = DateTime.MinValue;

    /// <summary>
    /// Initializes a new instance of <see cref="EnterpriseProvisioningSweeper"/>.
    /// </summary>
    public EnterpriseProvisioningSweeper(
        IServiceScopeFactory scopeFactory, IOptionsMonitor<AuthOptions> options, ILogger<EnterpriseProvisioningSweeper> logger)
    {
        _scopeFactory = scopeFactory;
        _options = options;
        _logger = logger;
    }

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(TimeSpan.FromMinutes(Math.Max(1, _options.CurrentValue.EnterpriseSweepIntervalMinutes)), stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }

            if (!await SweepOnceAsync(DateTime.UtcNow, stoppingToken))
            {
                break;
            }
        }
    }

    /// <summary>
    /// One sweep at <paramref name="now"/>, as a background run with its own correlation ID and span (GU-123). A failure
    /// is logged and the next sweep runs as planned. False when the host is stopping.
    /// </summary>
    internal async Task<bool> SweepOnceAsync(DateTime now, CancellationToken stoppingToken)
    {
        using var run = BackgroundRun.Start(_logger, "Enterprise provisioning sweep");
        try
        {
            await using var scope = _scopeFactory.CreateAsyncScope();
            // Registered only with an identity provider module that can provision (GroundUp.Auth.Keycloak)
            if (scope.ServiceProvider.GetService<GroundUp.Auth.Core.Abstractions.IIdentityProviderProvisioner>() is null)
            {
                return true;
            }

            var maintenance = scope.ServiceProvider.GetRequiredService<EnterpriseRealmMaintenance>();
            if (!maintenance.IsConfigured)
            {
                return true;
            }

            var options = _options.CurrentValue;
            var removed = await maintenance.RemoveStaleAsync(now.AddMinutes(-options.EnterpriseProvisioningTimeoutMinutes), stoppingToken);
            if (removed > 0)
            {
                _logger.LogWarning("Enterprise provisioning sweep: removed {Count} unfinished organizations", removed);
            }

            // GU-69 part 2: registration closed where the first admin accepted but closing it then failed
            var closed = await maintenance.CloseAllRegistrationAsync(stoppingToken);
            if (closed > 0)
            {
                _logger.LogInformation("Enterprise provisioning sweep: closed registration in {Count} realms", closed);
            }

            if (now - _lastRealmCheck >= TimeSpan.FromHours(options.EnterpriseRealmCheckIntervalHours))
            {
                var changed = await maintenance.SyncAllAsync(stoppingToken);
                // GU-69 part 2: console rights as the TenantAdmins say, and no other console rights
                await scope.ServiceProvider.GetRequiredService<EnterpriseConsoleRights>().ReconcileAllAsync(stoppingToken);
                _lastRealmCheck = now;
                if (changed > 0)
                {
                    _logger.LogInformation("Enterprise provisioning sweep: {Count} realms brought in step with the settings", changed);
                }
            }

            return true;
        }
        catch (OperationCanceledException)
        {
            return false;
        }
        catch (Exception ex)
        {
            run.Fail(ex);
            _logger.LogError(ex, "Enterprise provisioning sweep failed");
            return true;
        }
    }
}
