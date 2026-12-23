namespace GroundUp.Core.Security;

/// <summary>
/// What a list of rows about records needs to hide the restricted ones (GU-40): every secured type, and the reader's
/// visibility of each secured type found among the rows. Built by the module's service, applied by its store with
/// <see cref="RecordVisibilityFilter"/>.
/// </summary>
/// <param name="SecuredRecordTypes">Every secured type.</param>
/// <param name="Visibilities">The reader's visibility of each secured type among the rows.</param>
public sealed record RecordVisibilityQuery(IReadOnlyCollection<string> SecuredRecordTypes, IReadOnlyList<RecordVisibility> Visibilities)
{
    /// <summary>
    /// Works out the query for rows whose tagged types and scopes are <paramref name="tagged"/>; null without a visibility
    /// service (nothing is hidden).
    /// </summary>
    public static async Task<RecordVisibilityQuery?> ForAsync(
        IRecordVisibility? visibility,
        IEnumerable<(string RecordType, Guid ScopeId)> tagged,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(tagged);
        if (visibility is null)
        {
            return null;
        }

        var visibilities = new List<RecordVisibility>();
        foreach (var type in tagged.GroupBy(t => t.RecordType))
        {
            visibilities.Add(await visibility.ForAsync(type.Key, type.Select(t => t.ScopeId).Distinct().ToList(), cancellationToken));
        }

        return new RecordVisibilityQuery(visibility.SecuredRecordTypes, visibilities);
    }

    /// <summary>Whether one row (its record type and tag) is visible.</summary>
    public bool Allows(string? recordType, Guid? scopeId, Guid? accessKey) =>
        scopeId is not Guid scope || recordType is null || !SecuredRecordTypes.Contains(recordType)
        || Visibilities.Any(v => v.RecordType == recordType && v.Allows(scope, accessKey));
}
