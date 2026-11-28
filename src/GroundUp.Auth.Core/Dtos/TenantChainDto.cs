namespace GroundUp.Auth.Core.Dtos;

/// <summary>
/// A tenant and its parents (GU-103), most specific first: the tenant, its parent, and so on up
/// to a tenant without a parent.
/// </summary>
/// <param name="TenantIds">The tenant first, then each parent; empty for an unknown tenant.</param>
/// <param name="IsComplete">
/// True when the last tenant has no parent. False when the walk stopped at the depth limit (a
/// hierarchy that deep, or a cycle in hand-edited data); callers then treat the chain as broken.
/// </param>
public sealed record TenantChainDto(IReadOnlyList<Guid> TenantIds, bool IsComplete);
