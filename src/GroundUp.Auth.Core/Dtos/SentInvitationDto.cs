namespace GroundUp.Auth.Core.Dtos;

/// <summary>
/// An invitation just sent (created or resent) and its accept link, returned once to whoever sent it (GU-69 part 3), so
/// they can pass the link on themselves until invitation emails exist. Only the token's hash is stored, so the link is
/// never available again: reads return <see cref="InvitationDto"/>, which has no link. Resending gives a new link.
/// </summary>
/// <param name="Invitation">The invitation.</param>
/// <param name="AcceptUrl">
/// The accept link, with the token: on the organization's own host for an enterprise organization. A credential for the
/// invited email; never log it.
/// </param>
public sealed record SentInvitationDto(InvitationDto Invitation, string AcceptUrl);
