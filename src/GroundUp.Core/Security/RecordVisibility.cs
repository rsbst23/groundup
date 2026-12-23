namespace GroundUp.Core.Security;

/// <summary>
/// Which records of a secured type the reader may read in some scopes (GU-40, gap Q1), as lists, so a module whose rows
/// only carry a record's tag (stored events, audit entries) can filter them, in any database. See
/// <see cref="RecordVisibilityFilter"/> for a query, <see cref="Allows"/> for one row.
/// </summary>
/// <param name="RecordType">The secured type, as events name it (<c>Issue</c>).</param>
/// <param name="IsSystem">System access: everything is readable.</param>
/// <param name="Scopes">The rule of each scope asked about; other scopes show nothing.</param>
/// <param name="VisibleItems">Explicit: the items (containers or records) with an Allow and no Deny for the reader.</param>
/// <param name="DeniedItems">Implied: the items with a Deny for the reader.</param>
/// <param name="HideRecordsWithoutKey">Explicit: records without an access key are hidden too.</param>
public sealed record RecordVisibility(
    string RecordType,
    bool IsSystem,
    IReadOnlyList<ScopeVisibility> Scopes,
    IReadOnlyList<Guid> VisibleItems,
    IReadOnlyList<Guid> DeniedItems,
    bool HideRecordsWithoutKey)
{
    /// <summary>Whether a record tagged with <paramref name="scopeId"/> and <paramref name="accessKey"/> is readable.</summary>
    public bool Allows(Guid scopeId, Guid? accessKey)
    {
        if (IsSystem)
        {
            return true;
        }

        var scope = Scopes.FirstOrDefault(s => s.ScopeId == scopeId);
        return scope switch
        {
            null => false,
            { Mode: AccessMode.Off } => true,
            { FeatureHeld: false } => false,
            { Mode: AccessMode.Implied } => accessKey is not Guid key || !DeniedItems.Contains(key),
            _ => accessKey is Guid key ? VisibleItems.Contains(key) : !HideRecordsWithoutKey,
        };
    }
}
