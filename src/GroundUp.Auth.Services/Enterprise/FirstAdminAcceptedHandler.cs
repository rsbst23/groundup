using GroundUp.Auth.Core.Abstractions;
using GroundUp.Auth.Core.Enums;
using GroundUp.Auth.Data.Abstractions;
using GroundUp.Auth.Services.Events;
using GroundUp.Events;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace GroundUp.Auth.Services.Enterprise;

/// <summary>
/// After an enterprise organization's first admin accepted their invitation (GU-69 part 2, design §7): closes
/// registration in the organization's realm. The acceptance is already committed, so this never fails it: a failure
/// is logged, and the enterprise sweep closes registration on its next run (<c>RegistrationClosedAt</c> is still null).
/// </summary>
internal sealed class FirstAdminAcceptedHandler : IEventHandler<InvitationAccepted>
{
    private readonly IServiceProvider _services;
    private readonly ILogger<FirstAdminAcceptedHandler> _logger;

    public FirstAdminAcceptedHandler(IServiceProvider services, ILogger<FirstAdminAcceptedHandler> logger)
    {
        _services = services;
        _logger = logger;
    }

    /// <inheritdoc />
    public async Task HandleAsync(InvitationAccepted @event, CancellationToken cancellationToken = default)
    {
        if (@event.Kind != InvitationKind.FirstAdmin || @event.TenantId is not { } tenantId)
        {
            return;
        }

        try
        {
            // Resolved per event: an application without an identity provider module that provisions has none
            if (_services.GetService<IIdentityProviderProvisioner>() is null)
            {
                return;
            }

            var maintenance = _services.GetRequiredService<EnterpriseRealmMaintenance>();
            if (!maintenance.IsConfigured)
            {
                return;
            }

            var tenant = await _services.GetRequiredService<IEnterpriseOrganizationRepository>().GetAsync(tenantId, cancellationToken);
            if (tenant is { Success: true, Data: { RegistrationClosedAt: null } enterprise })
            {
                await maintenance.CloseRegistrationAsync(enterprise, cancellationToken);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "Registration of tenant {TenantId} could not be closed after its first admin accepted", tenantId);
        }
    }
}
