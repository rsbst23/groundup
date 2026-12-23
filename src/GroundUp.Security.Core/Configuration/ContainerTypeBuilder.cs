using System.Linq.Expressions;
using GroundUp.Core.Entities;

namespace GroundUp.Security.Core.Configuration;

/// <summary>
/// Names a container type: <c>c.Parent(a =&gt; a.ParentId).Scope(a =&gt; a.ProjectId, "project").Named(() =&gt; Text.Area, () =&gt; Text.Areas)</c>.
/// </summary>
/// <typeparam name="TContainer">The app's container entity.</typeparam>
public sealed class ContainerTypeBuilder<TContainer>
    where TContainer : BaseEntity
{
    private Expression<Func<TContainer, Guid?>>? _parent;
    private Expression<Func<TContainer, Guid>>? _scope;
    private string? _scopeLevelKey;
    private Func<string>? _singular;
    private Func<string>? _plural;
    private string _itemType = typeof(TContainer).Name;

    /// <summary>The container's parent column (null at the top).</summary>
    public ContainerTypeBuilder<TContainer> Parent(Expression<Func<TContainer, Guid?>> parent)
    {
        _parent = parent ?? throw new ArgumentNullException(nameof(parent));
        return this;
    }

    /// <summary>The container's scope column and the scope's level key.</summary>
    public ContainerTypeBuilder<TContainer> Scope(Expression<Func<TContainer, Guid>> scope, string levelKey)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(levelKey);
        _scope = scope ?? throw new ArgumentNullException(nameof(scope));
        _scopeLevelKey = levelKey;
        return this;
    }

    /// <summary>Its display name, one and several, as resource strings (D19): what users see instead of "container".</summary>
    public ContainerTypeBuilder<TContainer> Named(Func<string> singular, Func<string> plural)
    {
        _singular = singular ?? throw new ArgumentNullException(nameof(singular));
        _plural = plural ?? throw new ArgumentNullException(nameof(plural));
        return this;
    }

    /// <summary>The name grants store for it; the entity's type name by default. Never change it once grants exist.</summary>
    public ContainerTypeBuilder<TContainer> StoredAs(string itemType)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(itemType);
        _itemType = itemType;
        return this;
    }

    internal ContainerType<TContainer> Build() => new(
        _itemType,
        _parent ?? throw Missing("Parent"),
        _scope ?? throw Missing("Scope"),
        _scopeLevelKey!,
        _singular ?? throw Missing("Named"),
        _plural!);

    private static InvalidOperationException Missing(string call) =>
        new($"Container {typeof(TContainer).Name}: {call}(...) is required.");
}
