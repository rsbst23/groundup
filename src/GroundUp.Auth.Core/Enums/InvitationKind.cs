namespace GroundUp.Auth.Core.Enums;

/// <summary>
/// What an invitation is for (GU-69).
/// </summary>
public enum InvitationKind
{
    /// <summary>An organization's member invites someone (GU-68). Acceptance re-checks that its creator may still grant the role.</summary>
    Member = 0,

    /// <summary>
    /// The first admin of a new enterprise organization, sent when the organization is created. Its creator
    /// (a System Admin, or a self-service creator) is not a member, so acceptance does not re-check them. At
    /// most one is pending or accepted per organization.
    /// </summary>
    FirstAdmin = 1
}
