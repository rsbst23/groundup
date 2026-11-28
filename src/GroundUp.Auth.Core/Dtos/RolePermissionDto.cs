namespace GroundUp.Auth.Core.Dtos;

/// <summary>
/// One permission of a role's policies, with the policies that allow it and those that deny it
/// (GU-96, GU-103). A key denied by any policy is refused for the role's holders.
/// </summary>
/// <param name="Key">The permission key.</param>
/// <param name="Name">The permission's display name.</param>
/// <param name="Module">The module that defines the permission.</param>
/// <param name="GrantedBy">The role's policies that allow it, sorted by name.</param>
/// <param name="DeniedBy">The role's policies that deny it, sorted by name (GU-103). Empty when not given.</param>
public sealed record RolePermissionDto(string Key, string Name, string Module, List<EntityRefDto> GrantedBy, List<EntityRefDto>? DeniedBy = null)
{
    /// <summary>The role's policies that deny it, sorted by name (GU-103).</summary>
    public List<EntityRefDto> DeniedBy { get; init; } = DeniedBy ?? [];
}
