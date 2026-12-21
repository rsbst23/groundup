namespace GroundUp.Auth.Core.Dtos;

/// <summary>
/// Request to invite several people to the current tenant with one role (GU-69 part 2).
/// </summary>
/// <param name="Emails">The invitees' email addresses: at most <see cref="MaxEmails"/>; duplicates count once.</param>
/// <param name="RoleId">The role every invitee gets (a role the caller may grant).</param>
/// <param name="ExpiresAt">Optional expiry (UTC), as for one invitation.</param>
public sealed record CreateInvitationsDto(IReadOnlyList<string>? Emails, Guid RoleId, DateTime? ExpiresAt = null)
{
    /// <summary>The most emails one request takes.</summary>
    public const int MaxEmails = 50;
}

/// <summary>What became of one email of a <see cref="CreateInvitationsDto"/> (GU-69 part 2).</summary>
/// <param name="Email">The email as given (trimmed).</param>
/// <param name="Outcome">
/// <c>created</c>, <c>alreadyMember</c>, <c>alreadyInvited</c>, <c>invalid</c> (not an email address), or <c>refused</c>
/// (another reason, in <paramref name="Message"/>).
/// </param>
/// <param name="Invitation">The invitation, when created.</param>
/// <param name="Message">Why it was not created.</param>
/// <param name="AcceptUrl">The accept link, when created: returned once, as in <see cref="SentInvitationDto"/>.</param>
public sealed record InvitationBatchItemDto(
    string Email, string Outcome, InvitationDto? Invitation = null, string? Message = null, string? AcceptUrl = null);
