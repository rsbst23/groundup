namespace ProjectTracker.Api.Dev;

/// <summary>
/// A notice kept by the <see cref="DevMailbox"/> instead of being emailed (GU-125): "WEB-12 was assigned to you".
/// </summary>
/// <param name="EventId">The event it answers; one notice per event.</param>
/// <param name="UserId">Who it is for.</param>
/// <param name="To">Their name, as on the issue.</param>
/// <param name="Subject">What it says.</param>
/// <param name="IssueKey">The issue.</param>
/// <param name="SentAt">When it was "sent" (UTC).</param>
public sealed record DevNotice(Guid EventId, Guid UserId, string To, string Subject, string IssueKey, DateTime SentAt);