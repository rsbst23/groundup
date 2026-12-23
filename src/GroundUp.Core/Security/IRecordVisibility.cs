namespace GroundUp.Core.Security;

/// <summary>
/// What the current reader may read of a secured type (GU-40, gap Q1): for modules that keep rows about records (the
/// Events page, the Audit log) and must hide those of records the reader may not read. The security module implements
/// it; without it nothing is hidden.
/// </summary>
public interface IRecordVisibility
{
    /// <summary>The secured types, as events name their records (<c>Issue</c>).</summary>
    IReadOnlyCollection<string> SecuredRecordTypes { get; }

    /// <summary>The visibility of <paramref name="recordType"/>'s records at <paramref name="scopeIds"/> for the current reader.</summary>
    Task<RecordVisibility> ForAsync(string recordType, IReadOnlyCollection<Guid> scopeIds, CancellationToken cancellationToken = default);
}
