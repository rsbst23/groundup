using System.Linq.Expressions;
using GroundUp.Core.Security;

namespace GroundUp.Security.Core.Configuration;

/// <summary>
/// A secured type of the app (an issue, a document), as named at setup (GU-40, E1): its scope, its access key, what
/// the key points at (a container type, or the record itself for single-record grants), its permissions and defaults.
/// </summary>
public abstract class SecuredType
{
    /// <summary>Initializes a new instance of the <see cref="SecuredType"/> class.</summary>
    protected SecuredType(
        Type clrType,
        string itemType,
        string scopeLevelKey,
        string? containerItemType,
        SecuredTypePermissions permissions,
        AccessMode defaultMode,
        RecomputeMode defaultRecompute,
        bool hideRecordsWithoutKey)
    {
        ClrType = clrType;
        ItemType = itemType;
        ScopeLevelKey = scopeLevelKey;
        ContainerItemType = containerItemType;
        Permissions = permissions;
        DefaultMode = defaultMode;
        DefaultRecompute = defaultRecompute;
        HideRecordsWithoutKey = hideRecordsWithoutKey;
    }

    /// <summary>The secured entity.</summary>
    public Type ClrType { get; }

    /// <summary>The name single-record grants store for it.</summary>
    public string ItemType { get; }

    /// <summary>The level of its scope (for example "project").</summary>
    public string ScopeLevelKey { get; }

    /// <summary>The container type its access key points at, or null when grants are on the records themselves.</summary>
    public string? ContainerItemType { get; }

    /// <summary>True when grants are on the records themselves (no container).</summary>
    public bool UsesRecordGrants => ContainerItemType is null;

    /// <summary>The permissions its reads and writes are checked with.</summary>
    public SecuredTypePermissions Permissions { get; }

    /// <summary>The mode where a scope has not chosen one.</summary>
    public AccessMode DefaultMode { get; }

    /// <summary>The recompute where a scope has not chosen one.</summary>
    public RecomputeMode DefaultRecompute { get; }

    /// <summary>In Explicit mode, records without an access key are hidden too (D8).</summary>
    public bool HideRecordsWithoutKey { get; }

    /// <summary>The scope expression, untyped.</summary>
    public abstract LambdaExpression ScopeExpression { get; }

    /// <summary>The access key expression, untyped.</summary>
    public abstract LambdaExpression AccessKeyExpression { get; }
}
