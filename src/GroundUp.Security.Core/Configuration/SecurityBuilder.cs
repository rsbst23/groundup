using GroundUp.Core.Entities;

namespace GroundUp.Security.Core.Configuration;

/// <summary>
/// What an app secures (GU-40): <c>AddGroundUpSecurity(security =&gt; security.Container&lt;Area&gt;(...).Secure&lt;Issue&gt;(...))</c>.
/// Containers are named before the secured types that use them.
/// </summary>
public sealed class SecurityBuilder
{
    private readonly List<ContainerType> _containers = [];
    private readonly List<SecuredType> _securedTypes = [];

    /// <summary>Names a container type.</summary>
    public SecurityBuilder Container<TContainer>(Action<ContainerTypeBuilder<TContainer>> configure)
        where TContainer : BaseEntity
    {
        ArgumentNullException.ThrowIfNull(configure);
        if (_containers.Any(c => c.ClrType == typeof(TContainer)))
        {
            throw new InvalidOperationException($"Container {typeof(TContainer).Name} is named twice.");
        }

        var builder = new ContainerTypeBuilder<TContainer>();
        configure(builder);
        var container = builder.Build();
        if (_containers.Any(c => c.ItemType == container.ItemType) || _securedTypes.Any(s => s.ItemType == container.ItemType))
        {
            throw new InvalidOperationException($"The stored name {container.ItemType} is used twice.");
        }

        _containers.Add(container);
        return this;
    }

    /// <summary>Names a secured type.</summary>
    public SecurityBuilder Secure<TEntity>(Action<SecuredTypeBuilder<TEntity>> configure)
        where TEntity : BaseEntity, ITenantEntity
    {
        ArgumentNullException.ThrowIfNull(configure);
        if (_securedTypes.Any(s => s.ClrType == typeof(TEntity)))
        {
            throw new InvalidOperationException($"Secured type {typeof(TEntity).Name} is named twice.");
        }

        var builder = new SecuredTypeBuilder<TEntity>();
        configure(builder);
        var secured = builder.Build(_containers);
        if (_containers.Any(c => c.ItemType == secured.ItemType) || _securedTypes.Any(s => s.ItemType == secured.ItemType))
        {
            throw new InvalidOperationException($"The stored name {secured.ItemType} is used twice.");
        }

        _securedTypes.Add(secured);
        return this;
    }

    /// <summary>The options named so far.</summary>
    public SecurityOptions Build() => new(_containers.ToList(), _securedTypes.ToList());
}
