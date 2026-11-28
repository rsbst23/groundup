namespace GroundUp.Auth.Core.Dtos;

/// <summary>
/// Input DTO that replaces a policy's permissions with the given keys (GU-96).
/// </summary>
/// <param name="PermissionKeys">The keys the policy allows afterwards. An empty list (with no denied keys) removes them all.</param>
/// <param name="DeniedPermissionKeys">The keys the policy denies afterwards (GU-103). Optional; a key cannot be in both lists.</param>
public record SetPolicyPermissionsDto(List<string> PermissionKeys, List<string>? DeniedPermissionKeys = null);
