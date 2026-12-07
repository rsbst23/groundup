using GroundUp.Auth.Core.Enums;

namespace GroundUp.Auth.Core.Dtos;

/// <summary>
/// One permission of the catalogue for one member: its outcome, why, and the grants behind it
/// (GU-103). Uses the same rule as the permission checks.
/// </summary>
/// <param name="Key">The permission key.</param>
/// <param name="Name">The permission's name.</param>
/// <param name="Module">The module that defines it.</param>
/// <param name="Effect">Allowed, Denied or NotGranted.</param>
/// <param name="Reason">System Admin, Tenant Admin, Policy or None.</param>
/// <param name="Sources">The grants behind the outcome, by tenant then role then policy.</param>
public sealed record EffectivePermissionDto(
    string Key,
    string Name,
    string Module,
    EffectiveDecision Effect,
    EffectiveReason Reason,
    List<PermissionSourceDto> Sources);
