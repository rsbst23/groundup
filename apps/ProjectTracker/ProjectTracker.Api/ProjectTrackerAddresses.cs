namespace ProjectTracker.Api;

/// <summary>
/// Project Tracker's top-level address words (GU-117): the pages of an organization
/// (<c>/acme/projects/WEB</c>, or <c>/projects/WEB</c> on the organization's own host) and the pages
/// outside any organization. None may be an organization's slug, so they are reserved. The web app
/// reads the same words from <c>ProjectTracker.Web/src/routing/pageWords.json</c>; a test checks the
/// two lists agree.
/// </summary>
public static class ProjectTrackerAddresses
{
    /// <summary>Every top-level word of the web app's addresses.</summary>
    public static IReadOnlyList<string> PageWords { get; } =
    [
        // An organization's pages
        "for-you", "recent", "starred", "projects", "admin", "browse", "search",
        // Pages outside any organization
        "system", "session", "sign-in", "welcome", "wizard", "invite", "join", "mailbox", "diagnostics"
    ];
}
