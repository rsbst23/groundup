using GroundUp.Core.Scopes;
using GroundUp.Core.Security;

namespace GroundUp.Security;

/// <summary>
/// The resolver when no module resolves access (no auth module, D12 and Requirement 6.2): nothing is held, and
/// <see cref="DefaultAccessModeProvider"/> reports every secured type Off, so feature permissions alone apply.
/// The auth module replaces it.
/// </summary>
public sealed class SecurityOffRecordAccessResolver : IRecordAccessResolver
{
    /// <inheritdoc />
    public Task<RecordAccess> ResolveAsync(
        string permissionKey, IReadOnlyCollection<ScopeRef> scopes, Guid? userId = null, CancellationToken cancellationToken = default)
        => Task.FromResult(RecordAccess.None(scopes));
}
