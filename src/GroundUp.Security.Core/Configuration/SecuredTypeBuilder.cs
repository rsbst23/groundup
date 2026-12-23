using System.Linq.Expressions;
using GroundUp.Core.Entities;
using GroundUp.Core.Security;

namespace GroundUp.Security.Core.Configuration;

/// <summary>
/// Names a secured type: <c>s.Scope(i =&gt; i.ProjectId, "project").AccessKey(i =&gt; i.AreaId).InContainer&lt;Area&gt;().Permissions(...)</c>,
/// or <c>.AccessKey(d =&gt; d.AccessKey).RecordGrants()</c> for grants on the records themselves.
/// </summary>
/// <typeparam name="TEntity">The app's secured entity.</typeparam>
public sealed class SecuredTypeBuilder<TEntity>
    where TEntity : BaseEntity, ITenantEntity
{
    private Expression<Func<TEntity, Guid>>? _scope;
    private string? _scopeLevelKey;
    private Expression<Func<TEntity, Guid?>>? _accessKey;
    private Type? _container;
    private bool _recordGrants;
    private SecuredTypePermissions? _permissions;
    private AccessMode _mode = AccessMode.Explicit;
    private RecomputeMode _recompute = RecomputeMode.Immediate;
    private bool _hideRecordsWithoutKey;
    private string _itemType = typeof(TEntity).Name;

    /// <summary>The record's scope column and the scope's level key.</summary>
    public SecuredTypeBuilder<TEntity> Scope(Expression<Func<TEntity, Guid>> scope, string levelKey)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(levelKey);
        _scope = scope ?? throw new ArgumentNullException(nameof(scope));
        _scopeLevelKey = levelKey;
        return this;
    }

    /// <summary>The record's access key column: its container's id, its own id for single-record grants, or null.</summary>
    public SecuredTypeBuilder<TEntity> AccessKey(Expression<Func<TEntity, Guid?>> accessKey)
    {
        _accessKey = accessKey ?? throw new ArgumentNullException(nameof(accessKey));
        return this;
    }

    /// <summary>The access key is the id of a <typeparamref name="TContainer"/>, named with <c>Container&lt;TContainer&gt;</c>.</summary>
    public SecuredTypeBuilder<TEntity> InContainer<TContainer>()
        where TContainer : BaseEntity
    {
        _container = typeof(TContainer);
        return this;
    }

    /// <summary>Grants are on the records themselves; the access key is the record's own id while it is restricted.</summary>
    public SecuredTypeBuilder<TEntity> RecordGrants()
    {
        _recordGrants = true;
        return this;
    }

    /// <summary>The permissions its reads and writes are checked with.</summary>
    public SecuredTypeBuilder<TEntity> Permissions(string read, string create, string update, string delete)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(read);
        ArgumentException.ThrowIfNullOrWhiteSpace(create);
        ArgumentException.ThrowIfNullOrWhiteSpace(update);
        ArgumentException.ThrowIfNullOrWhiteSpace(delete);
        _permissions = new SecuredTypePermissions(read, create, update, delete);
        return this;
    }

    /// <summary>The mode where a scope has not chosen one; Explicit by default.</summary>
    public SecuredTypeBuilder<TEntity> Mode(AccessMode mode)
    {
        _mode = mode;
        return this;
    }

    /// <summary>The recompute where a scope has not chosen one; Immediate by default.</summary>
    public SecuredTypeBuilder<TEntity> Recompute(RecomputeMode recompute)
    {
        _recompute = recompute;
        return this;
    }

    /// <summary>In Explicit mode, hides records without an access key too (D8). Off by default: they are visible.</summary>
    public SecuredTypeBuilder<TEntity> HideRecordsWithoutKey(bool hide = true)
    {
        _hideRecordsWithoutKey = hide;
        return this;
    }

    /// <summary>The name single-record grants store for it; the entity's type name by default.</summary>
    public SecuredTypeBuilder<TEntity> StoredAs(string itemType)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(itemType);
        _itemType = itemType;
        return this;
    }

    internal SecuredType<TEntity> Build(IReadOnlyList<ContainerType> containers)
    {
        if (_scope is null)
        {
            throw Invalid("Scope(...) is required");
        }

        if (_container is null == !_recordGrants)
        {
            throw Invalid("name exactly one of InContainer<T>() or RecordGrants()");
        }

        string? containerItemType = null;
        if (_container is not null)
        {
            var container = containers.SingleOrDefault(c => c.ClrType == _container)
                ?? throw Invalid($"its container {_container.Name} must be named with Container<{_container.Name}>(...) first");
            if (container.ScopeLevelKey != _scopeLevelKey)
            {
                throw Invalid($"its scope level ({_scopeLevelKey}) differs from its container's ({container.ScopeLevelKey})");
            }

            containerItemType = container.ItemType;
        }

        return new SecuredType<TEntity>(
            _itemType,
            _scope ?? throw Invalid("Scope(...) is required"),
            _scopeLevelKey!,
            _accessKey ?? throw Invalid("AccessKey(...) is required"),
            containerItemType,
            _permissions ?? throw Invalid("Permissions(...) is required"),
            _mode,
            _recompute,
            _hideRecordsWithoutKey);
    }

    private static InvalidOperationException Invalid(string reason) =>
        new($"Secured type {typeof(TEntity).Name}: {reason}.");
}
