namespace GroundUp.Core.Security;

/// <summary>
/// Runs a block of code with secured records read for someone other than the current user (GU-40, gap Q2). By
/// default, background work already reads as the person who caused it: the outbox worker runs a durable listener as
/// the user whose change raised the event. Use this only where that is not right.
/// </summary>
public interface IRecordAccessScope
{
    /// <summary>The innermost block's override, or null outside any block.</summary>
    RecordAccessOverride? Current { get; }

    /// <summary>
    /// Until disposed, secured records are read without the record filter. For framework or app code that must see
    /// everything (a sweep, a recompute); never for code a request runs on a person's behalf. Logged with
    /// <paramref name="reason"/> each time.
    /// </summary>
    IDisposable AsSystem(string reason);

    /// <summary>Until disposed, secured records are read as <paramref name="userId"/> (a job run for its requester).</summary>
    IDisposable AsUser(Guid userId);
}
