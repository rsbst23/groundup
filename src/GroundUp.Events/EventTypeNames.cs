using System.Collections.Concurrent;
using System.Text;

namespace GroundUp.Events;

/// <summary>
/// The stable name of an event or listener type (GU-125), as the outbox stores it: the namespace and the name, with
/// generic arguments named the same way, and no assembly or version (an upgrade keeps waiting events deliverable).
/// <c>GroundUp.Events.EntityUpdatedEvent&lt;ProjectTracker.Api.Dtos.IssueDto&gt;</c>. Renaming or moving a type with
/// events waiting leaves them undeliverable (they fail with "unknown event type").
/// </summary>
public static class EventTypeNames
{
    private static readonly ConcurrentDictionary<Type, string> Names = new();

    /// <summary>The stable name of <paramref name="type"/>.</summary>
    public static string Of(Type type)
    {
        ArgumentNullException.ThrowIfNull(type);
        return Names.GetOrAdd(type, static t => Build(t, new StringBuilder()).ToString());
    }

    private static StringBuilder Build(Type type, StringBuilder name)
    {
        if (type.IsNested && type.DeclaringType is not null)
        {
            Build(type.DeclaringType, name).Append('+');
        }
        else if (!string.IsNullOrEmpty(type.Namespace))
        {
            name.Append(type.Namespace).Append('.');
        }

        var simple = type.Name;
        var tick = simple.IndexOf('`');
        name.Append(tick > 0 ? simple[..tick] : simple);
        if (!type.IsGenericType)
            return name;

        // Only the arguments this type adds (a nested type repeats its declaring type's)
        var arguments = type.GetGenericArguments();
        var inherited = type.IsNested && type.DeclaringType is not null ? type.DeclaringType.GetGenericArguments().Length : 0;
        if (arguments.Length <= inherited)
            return name;
        name.Append('<');
        for (var i = inherited; i < arguments.Length; i++)
        {
            if (i > inherited)
                name.Append(',');
            Build(arguments[i], name);
        }
        return name.Append('>');
    }
}
