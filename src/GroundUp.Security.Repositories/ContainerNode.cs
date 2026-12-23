namespace GroundUp.Security.Repositories;

/// <summary>A container of the tree a recompute reads: its id and its parent.</summary>
/// <param name="Id">The container.</param>
/// <param name="ParentId">Its parent, or null at the top.</param>
public sealed record ContainerNode(Guid Id, Guid? ParentId);
