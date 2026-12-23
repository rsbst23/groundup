namespace GroundUp.Security.Core.Entities;

/// <summary>
/// A computed grant of an item (GU-40, D6): its own grant or one inherited from a container above
/// (<see cref="SourceItemId"/>). The record filter matches <see cref="PairKey"/> and <see cref="PolicyId"/> against the
/// person's roles and the policies that allow or deny the action. Rewritten by a recompute, never edited.
/// </summary>
public sealed class EffectiveGrant
{
    /// <summary>The item the grant counts for.</summary>
    public Guid ItemId { get; set; }

    /// <summary><see cref="GroundUp.Core.Security.AccessPairKey"/> of the grant's role at the item's scope.</summary>
    public Guid PairKey { get; set; }

    /// <summary>The grant's policy.</summary>
    public Guid PolicyId { get; set; }

    /// <summary>The item the grant was made on: the item itself or a container above it.</summary>
    public Guid SourceItemId { get; set; }

    /// <summary>The item's scope.</summary>
    public Guid ScopeId { get; set; }

    /// <summary>The grant's role (for explanations).</summary>
    public Guid RoleId { get; set; }
}
