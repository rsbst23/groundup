using System.Linq.Expressions;

namespace GroundUp.Security.Core.Configuration;

/// <summary>
/// A container type of the app (a Discover level, a Project Tracker area), as named at setup (GU-40, D3, E1): its
/// entity, how to read its parent and scope, and its display name. GroundUp reads the app's table through these; it
/// keeps no copy of the tree (D13).
/// </summary>
public abstract class ContainerType
{
    /// <summary>Initializes a new instance of the <see cref="ContainerType"/> class.</summary>
    protected ContainerType(Type clrType, string itemType, string scopeLevelKey, Func<string> singular, Func<string> plural)
    {
        ClrType = clrType;
        ItemType = itemType;
        ScopeLevelKey = scopeLevelKey;
        Singular = singular;
        Plural = plural;
    }

    /// <summary>The container entity.</summary>
    public Type ClrType { get; }

    /// <summary>The name grants store for it (<see cref="Entities.AccessGrant.ItemType"/>).</summary>
    public string ItemType { get; }

    /// <summary>The level of its scope (for example "project").</summary>
    public string ScopeLevelKey { get; }

    /// <summary>Its display name, one (a resource string: "Area").</summary>
    public Func<string> Singular { get; }

    /// <summary>Its display name, several (a resource string: "Areas").</summary>
    public Func<string> Plural { get; }

    /// <summary>The parent expression, untyped (for providers that build queries over any container type).</summary>
    public abstract LambdaExpression ParentExpression { get; }

    /// <summary>The scope expression, untyped.</summary>
    public abstract LambdaExpression ScopeExpression { get; }
}
