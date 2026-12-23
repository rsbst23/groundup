namespace GroundUp.Core.Security;

/// <summary>
/// Who secured records are read for inside an <see cref="IRecordAccessScope"/> block: everything (system access,
/// with its reason) or a given person.
/// </summary>
public sealed record RecordAccessOverride
{
    private RecordAccessOverride(bool isSystem, Guid? userId, string? reason)
    {
        IsSystem = isSystem;
        UserId = userId;
        Reason = reason;
    }

    /// <summary>True for system access: the record filter adds nothing.</summary>
    public bool IsSystem { get; }

    /// <summary>The person records are read for, when not system access.</summary>
    public Guid? UserId { get; }

    /// <summary>Why system access was taken (logged).</summary>
    public string? Reason { get; }

    /// <summary>System access, for <paramref name="reason"/>.</summary>
    public static RecordAccessOverride System(string reason) => new(true, null, reason);

    /// <summary>Access as <paramref name="userId"/>.</summary>
    public static RecordAccessOverride User(Guid userId) => new(false, userId, null);
}
