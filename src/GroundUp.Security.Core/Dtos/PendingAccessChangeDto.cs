using GroundUp.Security.Core.Entities;

namespace GroundUp.Security.Core.Dtos;

/// <summary>A grant change waiting to be applied (GU-40, Deferred).</summary>
/// <param name="Id">The waiting change.</param>
/// <param name="ItemType">The item's type.</param>
/// <param name="RootItemId">The item whose grants changed.</param>
/// <param name="RequestedAt">When.</param>
/// <param name="RequestedBy">Who.</param>
/// <param name="Status">Pending or applying (applied ones are not listed).</param>
public sealed record PendingAccessChangeDto(
    Guid Id, string ItemType, Guid RootItemId, DateTime RequestedAt, string? RequestedBy, AccessRecomputeStatus Status);
