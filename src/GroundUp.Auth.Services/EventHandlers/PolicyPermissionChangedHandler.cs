using GroundUp.Auth.Core.Dtos;
using GroundUp.Events;
using Microsoft.Extensions.Logging;

namespace GroundUp.Auth.Services.EventHandlers;

/// <summary>
/// Handles events when policy-permission assignments are created or deleted.
/// <para>
/// Logs only. Cached permissions are not evicted here: the service that changed the policy bumps the
/// owner scope's <see cref="PermissionCacheVersions"/> version after saving (GU-96, GU-105), so every user
/// at that scope or below reloads on their next request on this instance, with or without an event bus. Other
/// instances refresh when their cached sets expire. The <see cref="UserRoleChangedHandler"/> evicts a
/// single user when they gain or lose a role.
/// </para>
/// </summary>
public sealed class PolicyPermissionChangedHandler :
    IEventHandler<EntityCreatedEvent<PolicyPermissionDto>>,
    IEventHandler<EntityDeletedEvent<PolicyPermissionDto>>
{
    private readonly ILogger<PolicyPermissionChangedHandler> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="PolicyPermissionChangedHandler"/> class.
    /// </summary>
    /// <param name="logger">Logger for diagnostic output.</param>
    public PolicyPermissionChangedHandler(ILogger<PolicyPermissionChangedHandler> logger)
    {
        _logger = logger;
    }

    /// <summary>
    /// Handles a policy-permission creation event. Logs the change for observability.
    /// The owner scope's permission cache version was bumped by the service that made the change.
    /// </summary>
    /// <param name="event">The entity created event containing the new policy-permission assignment.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    public Task HandleAsync(EntityCreatedEvent<PolicyPermissionDto> @event, CancellationToken cancellationToken = default)
    {
        var dto = @event.Entity;
        _logger.LogInformation(
            "PolicyPermission created: PolicyId={PolicyId}, PermissionId={PermissionId}. Cached permissions are refreshed through the owner scope's permission cache version",
            dto.PolicyId,
            dto.PermissionId);

        return Task.CompletedTask;
    }

    /// <summary>
    /// Handles a policy-permission deletion event. Logs the change for observability.
    /// The owner scope's permission cache version was bumped by the service that made the change.
    /// </summary>
    /// <param name="event">The entity deleted event for the removed policy-permission assignment.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    public Task HandleAsync(EntityDeletedEvent<PolicyPermissionDto> @event, CancellationToken cancellationToken = default)
    {
        _logger.LogInformation(
            "PolicyPermission deleted: EntityId={EntityId}. Cached permissions are refreshed through the owner scope's permission cache version",
            @event.EntityId);

        return Task.CompletedTask;
    }
}
