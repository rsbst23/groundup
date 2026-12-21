namespace GroundUp.Auth.Core.Dtos;

/// <summary>
/// A newly created enterprise organization (GU-69). Keycloak details such as the realm name are not part of it.
/// </summary>
/// <param name="Id">The organization's id.</param>
/// <param name="Name">Its name.</param>
/// <param name="Slug">Its slug.</param>
/// <param name="Address">Its own address (<c>https://acme.example.com</c>).</param>
/// <param name="FirstAdminEmail">Who was invited as its first admin.</param>
/// <param name="FirstAdminInvitationSent">Whether the invitation email was handed to the sender.</param>
/// <param name="FirstAdminAcceptUrl">
/// The first admin's accept link (GU-69 part 3), returned once to the creator to pass on, whether or not the email went;
/// as in <see cref="SentInvitationDto"/>.
/// </param>
public sealed record EnterpriseOrganizationDto(
    Guid Id, string Name, string Slug, string Address, string FirstAdminEmail, bool FirstAdminInvitationSent, string FirstAdminAcceptUrl);
