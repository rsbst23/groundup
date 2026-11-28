namespace GroundUp.Auth.Core.Dtos;

/// <summary>
/// Input DTO for creating a new policy.
/// </summary>
/// <param name="Name">The policy name.</param>
/// <param name="Description">The policy's description.</param>
/// <param name="PermissionKeys">Optional permission keys the policy allows from the start (GU-96).</param>
/// <param name="DeniedPermissionKeys">Optional permission keys the policy denies from the start (GU-103). A key cannot be in both lists.</param>
public record CreatePolicyDto(
    string Name,
    string? Description,
    List<string>? PermissionKeys = null,
    List<string>? DeniedPermissionKeys = null);
