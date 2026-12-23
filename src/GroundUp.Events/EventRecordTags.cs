using GroundUp.Core.Security;
using Microsoft.Extensions.DependencyInjection;

namespace GroundUp.Events;

/// <summary>
/// The tag of an event's record when it is published (GU-40): asked of <see cref="IRecordAccessTagger"/> for an event about
/// a record, so the outbox stores it and the listeners read it. Null without a tagger or for other events.
/// </summary>
internal static class EventRecordTags
{
    public static async Task<RecordAccessTag?> OfAsync(IEvent @event, IServiceProvider services, CancellationToken cancellationToken)
        => @event is IEntityEvent { RecordType: { Length: > 0 } type } entity && services.GetService<IRecordAccessTagger>() is { } tagger
            ? await tagger.TagAsync(type, entity.RecordId, cancellationToken)
            : null;
}
