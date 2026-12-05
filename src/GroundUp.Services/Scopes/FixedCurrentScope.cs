using GroundUp.Core.Abstractions;
using GroundUp.Core.Scopes;

namespace GroundUp.Services.Scopes;

/// <summary>
/// An <see cref="ICurrentScope"/> with a fixed answer, for code that runs outside a request (SDK use,
/// background jobs, tests), next to <c>SystemTenantContext</c> and <c>SystemCurrentUser</c>.
/// </summary>
public sealed class FixedCurrentScope : ICurrentScope
{
    private readonly ScopeRef? _scope;

    /// <summary>
    /// Initializes a new instance of the <see cref="FixedCurrentScope"/> class.
    /// </summary>
    /// <param name="scope">The scope to report, or null for none.</param>
    public FixedCurrentScope(ScopeRef? scope)
    {
        _scope = scope;
    }

    /// <inheritdoc />
    public Task<ScopeRef?> GetAsync(CancellationToken cancellationToken = default) => Task.FromResult(_scope);
}
