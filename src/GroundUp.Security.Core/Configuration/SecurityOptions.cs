using GroundUp.Core.Entities;

namespace GroundUp.Security.Core.Configuration;

/// <summary>
/// The secured types and container types an app named with <see cref="SecurityBuilder"/> (GU-40). Built once at
/// startup and registered as a singleton.
/// </summary>
public sealed class SecurityOptions
{
    internal SecurityOptions(IReadOnlyList<ContainerType> containers, IReadOnlyList<SecuredType> securedTypes)
    {
        Containers = containers;
        SecuredTypes = securedTypes;
    }

    /// <summary>The container types.</summary>
    public IReadOnlyList<ContainerType> Containers { get; }

    /// <summary>The secured types.</summary>
    public IReadOnlyList<SecuredType> SecuredTypes { get; }

    /// <summary>The secured type of <typeparamref name="TEntity"/>; throws when it was not named at setup.</summary>
    public SecuredType<TEntity> Secured<TEntity>()
        where TEntity : BaseEntity, ITenantEntity
        => SecuredTypes.OfType<SecuredType<TEntity>>().SingleOrDefault()
            ?? throw new InvalidOperationException(
                $"{typeof(TEntity).Name} is not a secured type: name it with AddGroundUpSecurity(security => security.Secure<{typeof(TEntity).Name}>(...)).");

    /// <summary>The container type stored under <paramref name="itemType"/>, or null.</summary>
    public ContainerType? Container(string itemType) => Containers.SingleOrDefault(c => c.ItemType == itemType);

    /// <summary>The container type of <paramref name="clrType"/>, or null.</summary>
    public ContainerType? ContainerOf(Type clrType) => Containers.SingleOrDefault(c => c.ClrType == clrType);

    /// <summary>The secured type of <paramref name="clrType"/>, or null.</summary>
    public SecuredType? SecuredOf(Type clrType) => SecuredTypes.SingleOrDefault(s => s.ClrType == clrType);
}
