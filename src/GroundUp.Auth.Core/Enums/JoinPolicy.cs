namespace GroundUp.Auth.Core.Enums;

/// <summary>
/// Who joins an enterprise organization at their first sign-in on its host (GU-69). Standard organizations ignore it.
/// </summary>
public enum JoinPolicy
{
    /// <summary>
    /// Everyone the organization's realm signs in joins, with the organization's default role when one is set. The
    /// company's identity provider decides who can sign in. The default.
    /// </summary>
    Open = 0,

    /// <summary>Only people with a pending invitation for their verified email join; anyone else is refused.</summary>
    PreRegisteredOnly = 1
}
