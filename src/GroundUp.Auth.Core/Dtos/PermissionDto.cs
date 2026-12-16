using GroundUp.Auth.Core.Enums;

namespace GroundUp.Auth.Core.Dtos;

/// <summary>
/// Read-only representation of a permission entity for API responses.
/// </summary>
/// <param name="Id">The unique identifier of the permission.</param>
/// <param name="Key">The programmatic permission key (e.g., "settings.read").</param>
/// <param name="Name">The human-readable permission name.</param>
/// <param name="Description">The permission's description.</param>
/// <param name="Module">The module that defines this permission.</param>
/// <param name="Resource">The resource the key names (<c>members</c> in <c>auth.members.read</c>); the module for a two-part key (GU-118).</param>
/// <param name="AccessLevel">The permission's access level, a number on the wire like <see cref="PermissionEffect"/> (GU-118).</param>
/// <param name="Requires">The keys of the permissions this one is not much use without (GU-118): advice, the check ignores it.</param>
public record PermissionDto(
    Guid Id,
    string Key,
    string Name,
    string? Description,
    string Module,
    string Resource,
    PermissionAccessLevel AccessLevel,
    IReadOnlyList<string> Requires);
