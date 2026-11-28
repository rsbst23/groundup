using GroundUp.Auth.Core.Enums;

namespace GroundUp.Auth.Core.Dtos;

/// <summary>
/// A permission of a policy with the policy's effect on it (GU-103). The same fields as
/// <see cref="PermissionDto"/>, plus <see cref="Effect"/>.
/// </summary>
/// <param name="Id">The permission id.</param>
/// <param name="Key">The permission key.</param>
/// <param name="Name">The permission's name.</param>
/// <param name="Description">The permission's description.</param>
/// <param name="Module">The module that defines the permission.</param>
/// <param name="Effect">Whether the policy allows or denies it.</param>
public sealed record PolicyPermissionEntryDto(
    Guid Id,
    string Key,
    string Name,
    string? Description,
    string Module,
    PermissionEffect Effect);
