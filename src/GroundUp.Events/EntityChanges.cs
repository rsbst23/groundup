using System.Text.Json;
using GroundUp.Events.Outbox;

namespace GroundUp.Events;

/// <summary>
/// Works out what changed between two versions of a record (GU-125), for <see cref="EntityUpdatedEvent{T}.Changes"/>.
/// Both are written as JSON the way the API writes them (camelCase) and compared field by field at the top level: a
/// nested object or list that differs is one change, with its whole old and new value. The audit fields
/// (<c>createdAt</c>, <c>createdBy</c>, <c>updatedAt</c>, <c>updatedBy</c>) are always left out.
/// </summary>
public static class EntityChanges
{
    private static readonly HashSet<string> AuditFields = new(StringComparer.OrdinalIgnoreCase)
    {
        "createdAt", "createdBy", "updatedAt", "updatedBy",
    };

    /// <summary>The fields that differ between <paramref name="before"/> and <paramref name="after"/>, in the record's order.</summary>
    /// <param name="before">The record before the change.</param>
    /// <param name="after">The record after the change.</param>
    /// <param name="ignore">Fields to leave out (camelCase, any casing), for example a long or secret one.</param>
    public static IReadOnlyList<FieldChange> Between<T>(T before, T after, IEnumerable<string>? ignore = null)
    {
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(after);
        var left = new HashSet<string>(ignore ?? [], StringComparer.OrdinalIgnoreCase);
        using var old = JsonSerializer.SerializeToDocument(before, EventJson.Options);
        using var now = JsonSerializer.SerializeToDocument(after, EventJson.Options);

        var oldFields = old.RootElement.EnumerateObject().ToDictionary(p => p.Name, p => p.Value.Clone(), StringComparer.Ordinal);
        var changes = new List<FieldChange>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var field in now.RootElement.EnumerateObject())
        {
            seen.Add(field.Name);
            if (AuditFields.Contains(field.Name) || left.Contains(field.Name))
                continue;
            oldFields.TryGetValue(field.Name, out var previous);
            var next = field.Value.Clone();
            if (!SameValue(previous, next))
                changes.Add(new FieldChange(field.Name, ValueOf(previous), ValueOf(next)));
        }
        // A field only the old version has (a derived type) is a change to no value
        foreach (var (name, previous) in oldFields)
        {
            if (seen.Contains(name) || AuditFields.Contains(name) || left.Contains(name) || previous.ValueKind == JsonValueKind.Null)
                continue;
            changes.Add(new FieldChange(name, previous, null));
        }
        return changes;
    }

    private static bool SameValue(JsonElement a, JsonElement b)
    {
        var aEmpty = a.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null;
        var bEmpty = b.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null;
        if (aEmpty || bEmpty)
            return aEmpty && bEmpty;
        return a.GetRawText() == b.GetRawText();
    }

    private static JsonElement? ValueOf(JsonElement value)
        => value.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null ? null : value;
}