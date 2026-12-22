namespace GroundUp.Audit.Core;

/// <summary>The actions of the entries written from a record's events (GU-39); a manual entry names its own (<c>project.key-changed</c>).</summary>
public static class AuditActions
{
    /// <summary>The record was created; the entry holds it.</summary>
    public const string Created = "created";

    /// <summary>The record was changed; the entry holds the changed fields with their old and new values.</summary>
    public const string Updated = "updated";

    /// <summary>The record was deleted.</summary>
    public const string Deleted = "deleted";
}