using GroundUp.Events;

namespace GroundUp.Auth.Services.Events;

/// <summary>
/// An invitation was accepted: the invitee signed in through its link and their membership is
/// Active (or they were already a member, see <see cref="AlreadyMember"/>).
/// </summary>
public sealed record InvitationAccepted : BaseEvent
{
    /// <summary>The accepted invitation.</summary>
    public required Guid InvitationId { get; init; }

    /// <summary>True when the invitee was already an active member; nothing changed but the invitation.</summary>
    public bool AlreadyMember { get; init; }

    /// <summary>
    /// The invitation's kind: <see cref="Core.Enums.InvitationKind.FirstAdmin"/> for an enterprise organization's first
    /// admin (GU-69), whose acceptance closes the realm's registration.
    /// </summary>
    public Core.Enums.InvitationKind Kind { get; init; }
}
