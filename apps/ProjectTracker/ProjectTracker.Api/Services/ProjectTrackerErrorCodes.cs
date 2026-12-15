namespace ProjectTracker.Api.Services;

/// <summary>Project Tracker's own error codes, next to GroundUp's <c>ErrorCodes</c>.</summary>
public static class ProjectTrackerErrorCodes
{
    /// <summary>Another workspace of the organization has this key (409, GU-117).</summary>
    public const string KeyTaken = "KEY_TAKEN";

    /// <summary>An update gave a workspace another key; keys are fixed once created (400, GU-117).</summary>
    public const string KeyCannotChange = "KEY_CANNOT_CHANGE";
}
