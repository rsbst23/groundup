namespace GroundUp.Auth.Core.Dtos;

/// <summary>
/// The permission links added to, removed from, and changed on a policy when its permissions are
/// replaced (GU-96, GU-103).
/// </summary>
/// <param name="Added">The new links.</param>
/// <param name="Removed">The links that were deleted.</param>
/// <param name="Changed">The links whose effect changed (GU-103). Empty when not given.</param>
public sealed record PolicyPermissionChangesDto(
    List<PolicyPermissionDto> Added,
    List<PolicyPermissionDto> Removed,
    List<PolicyPermissionDto>? Changed = null)
{
    /// <summary>The links whose effect changed (GU-103).</summary>
    public List<PolicyPermissionDto> Changed { get; init; } = Changed ?? [];

    /// <summary>True when the policy's permissions changed.</summary>
    public bool HasChanges => Added.Count > 0 || Removed.Count > 0 || Changed.Count > 0;
}
