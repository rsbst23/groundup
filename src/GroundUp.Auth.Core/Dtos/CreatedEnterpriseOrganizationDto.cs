namespace GroundUp.Auth.Core.Dtos;

/// <summary>
/// An enterprise organization the caller created (GU-69 part 3), so a self-service creator can follow its first admin's
/// invitation without our staff. No Keycloak details.
/// </summary>
/// <param name="Id">The organization's id.</param>
/// <param name="Name">Its name.</param>
/// <param name="Slug">Its slug.</param>
/// <param name="Address">Its own address (<c>https://acme.example.com</c>); null when the deployment's public URL is not set.</param>
/// <param name="FirstAdminInvitation">Its latest first-admin invitation (no link), or null when it has none.</param>
public sealed record CreatedEnterpriseOrganizationDto(
    Guid Id, string Name, string Slug, string? Address, InvitationDto? FirstAdminInvitation);
