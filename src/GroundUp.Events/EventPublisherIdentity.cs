using GroundUp.Core;
using GroundUp.Core.Abstractions;
using Microsoft.Extensions.DependencyInjection;

namespace GroundUp.Events;

/// <summary>
/// Who and where an event happened, from the event and the scope publishing it (GU-125, GU-39): the event's own
/// tenant and user when it sets them, else the request's (or the background work's); the user's name only when the
/// user is the signed-in one (or the delivery in progress is theirs), never guessed.
/// </summary>
internal static class EventPublisherIdentity
{
    /// <summary>The event's delivery details as published from <paramref name="services"/>.</summary>
    public static EventDeliveryInfo Of(IEvent @event, IServiceProvider services)
    {
        var currentUser = services.GetService<ICurrentUser>();
        var signedIn = NonEmpty(currentUser?.UserId);
        var tenantId = @event.TenantId ?? NonEmpty(services.GetService<ITenantContext>()?.TenantId);
        var userId = @event.UserId ?? signedIn ?? AmbientIdentity.UserId;
        var delivery = EventDelivery.Current;
        string? userName = null;
        if (userId is not null && userId == signedIn && !string.IsNullOrWhiteSpace(currentUser!.DisplayName))
            userName = currentUser.DisplayName.Trim();
        else if (userId is not null && delivery?.UserId == userId)
            userName = delivery.UserName;
        return new EventDeliveryInfo(
            @event.EventId,
            userId,
            userName,
            tenantId,
            // The registered context, else the framework's async-local one (a host without the API module)
            (services.GetService<ICorrelationContext>() ?? new CorrelationContext()).CorrelationId,
            @event.OccurredAt.Kind == DateTimeKind.Utc ? @event.OccurredAt : @event.OccurredAt.ToUniversalTime());
    }

    private static Guid? NonEmpty(Guid? id) => id is { } value && value != Guid.Empty ? value : null;
}