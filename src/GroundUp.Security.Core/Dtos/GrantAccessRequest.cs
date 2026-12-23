namespace GroundUp.Security.Core.Dtos;

/// <summary>Give <paramref name="RoleId"/> the policy <paramref name="PolicyId"/> on an item (GU-40).</summary>
/// <param name="ItemType">The item's type, as named at setup (a container type, or a secured type with record grants).</param>
/// <param name="ItemId">The container or record.</param>
/// <param name="RoleId">The role.</param>
/// <param name="PolicyId">The policy.</param>
public sealed record GrantAccessRequest(string ItemType, Guid ItemId, Guid RoleId, Guid PolicyId);
