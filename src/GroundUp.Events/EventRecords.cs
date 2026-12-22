using System.Collections.Concurrent;
using System.Reflection;

namespace GroundUp.Events;

/// <summary>The record an entity event is about (<see cref="IEntityEvent"/>): its type name and its <c>Id</c>.</summary>
internal static class EventRecords
{
    private static readonly ConcurrentDictionary<Type, PropertyInfo?> IdProperties = new();

    /// <summary><c>IssueDto</c> → <c>Issue</c>; other names as they are.</summary>
    public static string TypeName(Type type)
    {
        var name = type.Name;
        var tick = name.IndexOf('`');
        if (tick > 0)
            name = name[..tick];
        return name.Length > 3 && name.EndsWith("Dto", StringComparison.Ordinal) ? name[..^3] : name;
    }

    /// <summary>The value of the entity's public <c>Id</c> property as text, or null when it has none.</summary>
    public static string? IdOf(object? entity)
    {
        if (entity is null)
            return null;
        var property = IdProperties.GetOrAdd(entity.GetType(), static type => type.GetProperty("Id", BindingFlags.Public | BindingFlags.Instance));
        return property?.GetValue(entity)?.ToString();
    }
}
