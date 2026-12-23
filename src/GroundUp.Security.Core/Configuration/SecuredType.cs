using System.Linq.Expressions;
using GroundUp.Core.Entities;
using GroundUp.Core.Security;

namespace GroundUp.Security.Core.Configuration;

/// <summary>A secured type for <typeparamref name="TEntity"/> (see <see cref="SecuredType"/>).</summary>
/// <typeparam name="TEntity">The app's secured entity.</typeparam>
public sealed class SecuredType<TEntity> : SecuredType
    where TEntity : BaseEntity, ITenantEntity
{
    /// <summary>Initializes a new instance of the <see cref="SecuredType{TEntity}"/> class.</summary>
    public SecuredType(
        string itemType,
        Expression<Func<TEntity, Guid>> scope,
        string scopeLevelKey,
        Expression<Func<TEntity, Guid?>> accessKey,
        string? containerItemType,
        SecuredTypePermissions permissions,
        AccessMode defaultMode,
        RecomputeMode defaultRecompute,
        bool hideRecordsWithoutKey)
        : base(typeof(TEntity), itemType, scopeLevelKey, containerItemType, permissions, defaultMode, defaultRecompute, hideRecordsWithoutKey)
    {
        Scope = scope;
        AccessKey = accessKey;
        ScopeOf = scope.Compile();
        AccessKeyOf = accessKey.Compile();
    }

    /// <summary>The record's scope.</summary>
    public Expression<Func<TEntity, Guid>> Scope { get; }

    /// <summary>The record's access key: its container's id, its own id, or null.</summary>
    public Expression<Func<TEntity, Guid?>> AccessKey { get; }

    /// <summary><see cref="Scope"/>, compiled, for a record in memory.</summary>
    public Func<TEntity, Guid> ScopeOf { get; }

    /// <summary><see cref="AccessKey"/>, compiled, for a record in memory.</summary>
    public Func<TEntity, Guid?> AccessKeyOf { get; }

    /// <inheritdoc />
    public override LambdaExpression ScopeExpression => Scope;

    /// <inheritdoc />
    public override LambdaExpression AccessKeyExpression => AccessKey;
}
