namespace GroundUp.Auth.Core.Dtos;

/// <summary>
/// The policies that allow and that deny one permission, among the policies owned at some scopes (GU-40): what an
/// object-level grant's policy is matched against.
/// </summary>
/// <param name="Allowing">Policies with an Allow for the permission.</param>
/// <param name="Denying">Policies with a Deny for the permission.</param>
public sealed record PermissionPolicyIdsDto(IReadOnlyList<Guid> Allowing, IReadOnlyList<Guid> Denying);
