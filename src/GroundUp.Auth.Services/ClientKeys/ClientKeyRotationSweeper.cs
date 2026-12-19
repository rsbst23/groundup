using GroundUp.Auth.Core;
using GroundUp.Auth.Core.Abstractions;
using GroundUp.Auth.Core.Dtos;
using GroundUp.Auth.Core.Enums;
using GroundUp.Auth.Data.Abstractions;
using GroundUp.Auth.Services.Configuration;
using GroundUp.Core.Abstractions;
using GroundUp.Core.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace GroundUp.Auth.Services.ClientKeys;

/// <summary>
/// Runs the client key rotation (GU-143 design §6.5): every <see cref="AuthOptions.ClientKeyRotationIntervalMinutes"/>
/// it advances the rotation until nothing changes, once every <see cref="AuthOptions.EnterpriseRealmCheckIntervalHours"/>
/// it checks that every client carries the published keys, and once a day it warns about keys GroundUp cannot replace
/// itself (imported keys, the provisioning client's key) as their date nears. Does nothing until the identity
/// provider's admin access is set up, or without an identity provider package (G1, G17).
/// </summary>
public sealed class ClientKeyRotationSweeper : BackgroundService
{
    /// <summary>The most steps one run takes (a full rotation is four; more means another instance is moving too).</summary>
    private const int MaxStepsPerRun = 8;

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IOptionsMonitor<AuthOptions> _options;
    private readonly ILogger<ClientKeyRotationSweeper> _logger;
    private readonly Dictionary<string, DateOnly> _warned = new(StringComparer.Ordinal);
    private DateTime _lastCheck = DateTime.MinValue;

    /// <summary>
    /// Initializes a new instance of <see cref="ClientKeyRotationSweeper"/>.
    /// </summary>
    public ClientKeyRotationSweeper(IServiceScopeFactory scopeFactory, IOptionsMonitor<AuthOptions> options, ILogger<ClientKeyRotationSweeper> logger)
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
                await Task.Delay(TimeSpan.FromMinutes(Math.Max(1, _options.CurrentValue.ClientKeyRotationIntervalMinutes)), stoppingToken);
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
    /// One run at <paramref name="now"/>, as a background run with its own correlation ID and span (GU-123). A failure
    /// is logged and the next run goes ahead as planned. False when the host is stopping.
    /// </summary>
    internal async Task<bool> SweepOnceAsync(DateTime now, CancellationToken stoppingToken)
    {
        using var run = BackgroundRun.Start(_logger, "Client key rotation");
        try
        {
            await using var scope = _scopeFactory.CreateAsyncScope();
            var publisher = scope.ServiceProvider.GetService<IClientKeyPublisher>();
            if (publisher is null || !publisher.IsConfigured)
            {
                return true;
            }

            var rotator = scope.ServiceProvider.GetRequiredService<ClientKeyRotator>();
            for (var step = 0; step < MaxStepsPerRun; step++)
            {
                var done = await rotator.AdvanceAsync(ClientKeyPurpose.KeycloakClients, now, cancellationToken: stoppingToken);
                if (done is ClientKeyRotationStep.None or ClientKeyRotationStep.Blocked
                    or ClientKeyRotationStep.PublishPending or ClientKeyRotationStep.RetirePending)
                {
                    break;
                }
            }

            await rotator.AdvanceAsync(ClientKeyPurpose.Provisioning, now, cancellationToken: stoppingToken);

            if (now - _lastCheck >= TimeSpan.FromHours(Math.Max(1, _options.CurrentValue.EnterpriseRealmCheckIntervalHours)))
            {
                var behind = await rotator.CheckAllAsync(now, stoppingToken);
                _lastCheck = now;
                if (behind > 0)
                {
                    _logger.LogWarning("Client key check: {Behind} clients do not carry the published keys; run the setup step keycloak-bootstrap again if this stays", behind);
                }
            }

            await WarnAsync(scope.ServiceProvider, now, stoppingToken);
            return true;
        }
        catch (OperationCanceledException)
        {
            return false;
        }
        catch (Exception ex)
        {
            run.Fail(ex);
            _logger.LogError(ex, "Client key rotation failed");
            return true;
        }
    }

    /// <summary>One Warning a day per key GroundUp cannot replace itself, from <c>warning-days</c> before its date (Requirement 5.6).</summary>
    private async Task WarnAsync(IServiceProvider services, DateTime now, CancellationToken cancellationToken)
    {
        var settings = services.GetRequiredService<ISettingsService>();
        var warningDays = await settings.GetAsync<int>(ClientKeySettingKeys.WarningDays, cancellationToken);
        var window = TimeSpan.FromDays(Math.Clamp(
            warningDays.Success && warningDays.Data > 0 ? warningDays.Data : ClientKeySettingKeys.WarningDaysDefault,
            ClientKeySettingKeys.WarningDaysMin, ClientKeySettingKeys.WarningDaysMax));
        var keys = services.GetRequiredService<IClientKeyRepository>();
        var today = DateOnly.FromDateTime(now);

        foreach (var purpose in new[] { ClientKeyPurpose.KeycloakClients, ClientKeyPurpose.Provisioning })
        {
            var active = await keys.GetActiveAsync(purpose, cancellationToken);
            if (active is null || !NeedsAPerson(active) || active.RotationDueAt - now > window)
            {
                continue;
            }

            if (_warned.TryGetValue(active.Kid, out var last) && last == today)
            {
                continue;
            }

            _warned[active.Kid] = today;
            if (purpose == ClientKeyPurpose.Provisioning)
            {
                _logger.LogWarning(
                    "The provisioning client's key {Kid} is due on {DueAt:yyyy-MM-dd}; run the setup step keycloak-bootstrap with replaceProvisioningKey to replace it",
                    active.Kid, active.RotationDueAt);
            }
            else
            {
                _logger.LogWarning(
                    "The imported client key {Kid} is due on {DueAt:yyyy-MM-dd}; import its replacement, or use Rotate now to go back to a generated key",
                    active.Kid, active.RotationDueAt);
            }
        }
    }

    // Generated Keycloak-client keys rotate themselves; an imported key and the provisioning client's key need a person
    private static bool NeedsAPerson(StoredClientKeyDto key)
        => key.Purpose == ClientKeyPurpose.Provisioning || key.Origin == ClientKeyOrigin.Imported;
}
