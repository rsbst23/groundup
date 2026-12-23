using System.Linq.Expressions;
using GroundUp.Core.Entities;

namespace GroundUp.Security.Core.Configuration;

/// <summary>A container type for <typeparamref name="TContainer"/> (see <see cref="ContainerType"/>).</summary>
/// <typeparam name="TContainer">The app's container entity.</typeparam>
public sealed class ContainerType<TContainer> : ContainerType
    where TContainer : BaseEntity
{
    /// <summary>Initializes a new instance of the <see cref="ContainerType{TContainer}"/> class.</summary>
    public ContainerType(
        string itemType,
        Expression<Func<TContainer, Guid?>> parent,
        Expression<Func<TContainer, Guid>> scope,
        string scopeLevelKey,
        Func<string> singular,
        Func<string> plural)
        : base(typeof(TContainer), itemType, scopeLevelKey, singular, plural)
    {
        Parent = parent;
        Scope = scope;
    }

    /// <summary>The container's parent, or null at the top.</summary>
    public Expression<Func<TContainer, Guid?>> Parent { get; }

    /// <summary>The container's scope.</summary>
    public Expression<Func<TContainer, Guid>> Scope { get; }

    /// <inheritdoc />
    public override LambdaExpression ParentExpression => Parent;

    /// <inheritdoc />
    public override LambdaExpression ScopeExpression => Scope;
}
