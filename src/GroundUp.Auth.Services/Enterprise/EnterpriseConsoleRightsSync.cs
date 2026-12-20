using GroundUp.Auth.Core.Abstractions;
using GroundUp.Auth.Core.Dtos;
using GroundUp.Auth.Data.Abstractions;
using GroundUp.Events;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace GroundUp.Auth.Services.Enterprise;

/// <summary>
/// Keeps an enterprise realm's console rights in step when someone's roles in the organization change (GU-69 part 2,
/// design §8): becoming or stopping being TenantAdmin, and being removed (each removed assignment publishes a deleted
/// event). Every role change in an enterprise organization reconciles it; role changes are rare and the reconcile reads
/// three role lists. It never fails the role change: a failure is logged, and the sweep's daily check repairs it.
/// </summary>
internal sealed class EnterpriseConsoleRightsSync :
    IEventHandler<EntityCreatedEvent<UserRoleDto>>,
    IEventHandler<EntityDeletedEvent<UserRoleDto>>
{
    private readonly IServiceProvider _services;
    private readonly ILogger<EnterpriseConsoleRightsSync> _logger;

    public EnterpriseConsoleRightsSync(IServiceProvider services, ILogger<EnterpriseConsoleRightsSync> logger)
    {
        _services = services;
        _logger = logger;
    }

    /// <inheritdoc />
    public Task HandleAsync(EntityCreatedEvent<UserRoleDto> @event, CancellationToken cancellationToken = default)
        => SyncAsync(@event.TenantId ?? @event.Entity.TenantId, cancellationToken);

    /// <inheritdoc />
    public Task HandleAsync(EntityDeletedEvent<UserRoleDto> @event, CancellationToken cancellationToken = default)
        => @event.TenantId is { } tenantId ? SyncAsync(tenantId, cancellationToken) : Task.CompletedTask;

    private async Task SyncAsync(Guid tenantId, CancellationToken cancellationToken)
    {
        try
        {
            if (_services.GetService<IIdentityProviderProvisioner>() is not { IsConfigured: true })
            {
                return;
            }

            // Only enterprise organizations are found; anything else (a standard organization, a workspace) is not
            var tenant = await _services.GetRequiredService<IEnterpriseOrganizationRepository>().GetAsync(tenantId, cancellationToken);
            if (tenant is { Success: true, Data: { } enterprise })
            {
                await _services.GetRequiredService<EnterpriseConsoleRights>().ReconcileAsync(enterprise, removeOtherRights: false, cancellationToken);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "Console rights of tenant {TenantId} could not be brought in step after a role change", tenantId);
        }
    }
}
