namespace GroundUp.Security.Core.Dtos;

/// <summary>A grant that counts for an item (GU-40): its own, or one inherited from a container above it.</summary>
/// <param name="Id">The grant.</param>
/// <param name="ItemType">The type of the item it was made on.</param>
/// <param name="ItemId">The item it was made on: the item asked about, or a container above it.</param>
/// <param name="ScopeId">The item's scope.</param>
/// <param name="RoleId">The role.</param>
/// <param name="PolicyId">The policy.</param>
/// <param name="Inherited">True when it was made on a container above the item asked about.</param>
public sealed record AccessGrantDto(Guid Id, string ItemType, Guid ItemId, Guid ScopeId, Guid RoleId, Guid PolicyId, bool Inherited);
