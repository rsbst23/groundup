using GroundUp.Core.Entities;

namespace GroundUp.Security.Core.Entities;

/// <summary>
/// A grant change waiting to be applied where the recompute is Deferred (GU-40, D7, design E6): the item whose effective
/// grants (and those below it) must be recomputed. Applying takes a scope's pending rows, recomputes and marks them applied.
/// </summary>
public sealed class AccessRecompute : BaseEntity, ITenantEntity
{
    /// <inheritdoc />
    public Guid TenantId { get; set; }

    /// <summary>The scope of the item.</summary>
    public Guid ScopeId { get; set; }

    /// <summary>The item's type, as named at setup.</summary>
    public string ItemType { get; set; } = string.Empty;

    /// <summary>The item to recompute, with everything below it.</summary>
    public Guid RootItemId { get; set; }

    /// <summary>When the change was made.</summary>
    public DateTime RequestedAt { get; set; }

    /// <summary>Who made it.</summary>
    public string? RequestedBy { get; set; }

    /// <summary>Pending, applying or applied.</summary>
    public AccessRecomputeStatus Status { get; set; }

    /// <summary>When it was applied.</summary>
    public DateTime? AppliedAt { get; set; }
}
