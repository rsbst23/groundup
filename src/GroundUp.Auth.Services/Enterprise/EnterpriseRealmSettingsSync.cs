using GroundUp.Auth.Core;
using GroundUp.Auth.Data.Abstractions;
using GroundUp.Core.Diagnostics;
using GroundUp.Core.Scopes;
using GroundUp.Events;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace GroundUp.Auth.Services.Enterprise;

/// <summary>
/// Keeps enterprise realms in step when a setting they take changes (GU-69, design §9a): the token and absolute
/// session lifetimes (System or an organization) and the password length (System). A change at an organization
/// updates its realm; a change at System updates every enterprise realm, each with its own resolved values. It never
/// fails the setting's write: a failure is logged, and the sweep's daily check fixes what was missed.
/// </summary>
internal sealed class EnterpriseRealmSettingsSync : IEventHandler<SettingChangedEvent>
{
    private static readonly HashSet<string> Keys = new(StringComparer.Ordinal)
    {
        SessionSettingKeys.TokenLifetimeMinutes,
        SessionSettingKeys.AbsoluteLifetimeMinutes,
        EnterpriseSettingKeys.PasswordMinLength
    };

    private readonly IServiceProvider _services;
    private readonly ILogger<EnterpriseRealmSettingsSync> _logger;

    public EnterpriseRealmSettingsSync(IServiceProvider services, ILogger<EnterpriseRealmSettingsSync> logger)
    {
        _services = services;
        _logger = logger;
    }

    /// <inheritdoc />
    public async Task HandleAsync(SettingChangedEvent @event, CancellationToken cancellationToken = default)
    {
        if (!Keys.Contains(@event.SettingKey))
        {
            return;
        }

        try
        {
            // Resolved per event: an application without an identity provider module that provisions has none
            if (_services.GetService<GroundUp.Auth.Core.Abstractions.IIdentityProviderProvisioner>() is null)
            {
                return;
            }

            var maintenance = _services.GetRequiredService<EnterpriseRealmMaintenance>();
            if (!maintenance.IsConfigured)
            {
                return;
            }

            if (@event.ScopeId == ScopeIds.System)
            {
                using var run = BackgroundRun.Start(_logger, "Enterprise realms: settings changed at System");
                await maintenance.SyncAllAsync(cancellationToken);
                return;
            }

            var tenant = await _services.GetRequiredService<IEnterpriseOrganizationRepository>().GetAsync(@event.ScopeId, cancellationToken);
            if (tenant is { Success: true, Data: { } enterprise })
            {
                var result = await maintenance.SyncAsync(enterprise, cancellationToken);
                if (!result.Success)
                {
                    _logger.LogWarning("Realm {RealmName} of {TenantId} could not be brought in step after {SettingKey} changed: {Reason}",
                        enterprise.RealmName, enterprise.Id, @event.SettingKey, result.Message);
                }
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "Enterprise realms could not be brought in step after {SettingKey} changed", @event.SettingKey);
        }
    }
}
