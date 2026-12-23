namespace GroundUp.Core.Security;

/// <summary>
/// The tag of an event's record (GU-40, gap Q1): its scope and access key when it is of a secured type, else null.
/// The event buses ask it when an event about a record is published, in the change's request. The security module
/// implements it; without it no event is tagged.
/// </summary>
public interface IRecordAccessTagger
{
    /// <summary>The tag of the record <paramref name="recordId"/> of <paramref name="recordType"/> (an event's <c>RecordType</c>), or null.</summary>
    Task<RecordAccessTag?> TagAsync(string recordType, string? recordId, CancellationToken cancellationToken = default);
}
