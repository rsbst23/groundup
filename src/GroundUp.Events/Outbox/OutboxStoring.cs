namespace GroundUp.Events.Outbox;

/// <summary>Which published events the outbox stores (GU-125, R1.5).</summary>
public enum OutboxStoring
{
    /// <summary>Only events that have at least one <see cref="IDurableEventHandler{T}"/>: the others cost nothing extra.</summary>
    Listened = 0,

    /// <summary>
    /// Every event, less the types left out with <see cref="OutboxOptions.Skip{TEvent}"/>; for an Events page. Stored
    /// events hold their content (a record's fields, which can include names and emails): only people allowed to read
    /// events see it, and logs never include it.
    /// </summary>
    All = 1,
}