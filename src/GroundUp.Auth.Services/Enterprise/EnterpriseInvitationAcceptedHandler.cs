using GroundUp.Auth.Core.Abstractions;
using GroundUp.Auth.Core.Enums;
using GroundUp.Auth.Data.Abstractions;
using GroundUp.Auth.Services.Events;
using GroundUp.Events;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace GroundUp.Auth.Services.Enterprise;

/// <summary>
/// After an invitation to an enterprise organization was accepted (GU-69 part 2, design §7 and §8): the first admin's
/// acceptance closes registration in the organization's realm, and every acceptance brings the realm's console rights in
/// step (an accepted TenantAdmin can now manage identity providers). The acceptance is already committed, so this never
/// fails it: a failure is logged, and the enterprise sweep repairs it (registration on its next run, rights daily).
/// </summary>
internal sealed class EnterpriseInvitationAcceptedHandler : IEventHandler<InvitationAccepted>
{
    private readonly IServiceProvider _services;
    private readonly ILogger<EnterpriseInvitationAcceptedHandler> _logger;

    public EnterpriseInvitationAcceptedHandler(IServiceProvider services, ILogger<EnterpriseInvitationAcceptedHandler> logger)
    {
        _services = services;
        _logger = logger;
    }

    /// <inheritdoc />
    public async Task HandleAsync(InvitationAccepted @event, CancellationToken cancellationToken = default)
    {
        if (@event.TenantId is not { } tenantId)
        {
            return;
        }

        try
        {
            // Resolved per event: an application without an identity provider module that provisions has none
            if (_services.GetService<IIdentityProviderProvisioner>() is not { IsConfigured: true })
            {
                return;
            }

            var tenant = await _services.GetRequiredService<IEnterpriseOrganizationRepository>().GetAsync(tenantId, cancellationToken);
            if (tenant is not { Success: true, Data: { } enterprise })
            {
                return;
            }

            if (@event.Kind == InvitationKind.FirstAdmin && enterprise.RegistrationClosedAt is null)
            {
                await _services.GetRequiredService<EnterpriseRealmMaintenance>().CloseRegistrationAsync(enterprise, cancellationToken);
            }

            await _services.GetRequiredService<EnterpriseConsoleRights>().ReconcileAsync(enterprise, removeOtherRights: false, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "Realm of tenant {TenantId} could not be brought in step after an invitation was accepted", tenantId);
        }
    }
}
