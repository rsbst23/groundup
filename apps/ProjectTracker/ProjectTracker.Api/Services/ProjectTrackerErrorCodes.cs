namespace ProjectTracker.Api.Services;

/// <summary>Project Tracker's own error codes, next to GroundUp's <c>ErrorCodes</c>.</summary>
public static class ProjectTrackerErrorCodes
{
    /// <summary>Another project of the organization has this key (409, GU-117).</summary>
    public const string KeyTaken = "KEY_TAKEN";

    /// <summary>Another project of the organization has this name (409, GU-113).</summary>
    public const string NameTaken = "PROJECT_NAME_TAKEN";

    /// <summary>A list across projects names no assignee, only Unassigned, or more than 20 (400, GU-92D).</summary>
    public const string AssigneeRequired = "ASSIGNEE_REQUIRED";

    /// <summary>Another area with the same parent has this name (409, GU-40).</summary>
    public const string AreaNameTaken = "AREA_NAME_TAKEN";

    /// <summary>The area still holds issues or areas, so it cannot be deleted (409, GU-40).</summary>
    public const string AreaNotEmpty = "AREA_NOT_EMPTY";

    /// <summary>The person already has the most stars allowed in the organization (400, GU-122).</summary>
    public const string StarLimitReached = "STAR_LIMIT_REACHED";

}
