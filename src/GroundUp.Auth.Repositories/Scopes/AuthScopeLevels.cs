using GroundUp.Core.Abstractions;
using GroundUp.Core.Scopes;

namespace GroundUp.Auth.Repositories.Scopes;

/// <summary>
/// The System and Tenant level ids the auth repositories write with scoped rows (GU-105). Until
/// memberships, roles and assignments are scope-aware end to end (GU-105 tasks 6 to 9), a scope id is
/// either <see cref="ScopeIds.System"/> (the System level) or a tenant id (the Tenant level).
/// </summary>
public sealed class AuthScopeLevels
{
    private readonly IScopeLevelRegistry _levels;

    /// <summary>
    /// Initializes a new instance of the <see cref="AuthScopeLevels"/> class.
    /// </summary>
    /// <param name="levels">The registered scope levels.</param>
    public AuthScopeLevels(IScopeLevelRegistry levels)
    {
        _levels = levels;
    }

    /// <summary>The System level id.</summary>
    /// <exception cref="InvalidOperationException">The levels have not been synced.</exception>
    public Task<Guid> SystemLevelIdAsync(CancellationToken cancellationToken = default)
        => RequiredAsync(ScopeLevelKeys.System, cancellationToken);

    /// <summary>The Tenant level id. The auth module requires a Tenant level.</summary>
    /// <exception cref="InvalidOperationException">The Tenant level is not registered or not synced.</exception>
    public Task<Guid> TenantLevelIdAsync(CancellationToken cancellationToken = default)
        => RequiredAsync(ScopeLevelKeys.Tenant, cancellationToken);

    /// <summary>The level of a scope id: System for <see cref="ScopeIds.System"/>, else Tenant.</summary>
    /// <param name="scopeId">The scope id.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    public Task<Guid> LevelIdForAsync(Guid scopeId, CancellationToken cancellationToken = default)
        => scopeId == ScopeIds.System ? SystemLevelIdAsync(cancellationToken) : TenantLevelIdAsync(cancellationToken);

    /// <summary>The key of every registered level, by id.</summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    public async Task<IReadOnlyDictionary<Guid, string>> KeysAsync(CancellationToken cancellationToken = default)
        => (await _levels.GetAllAsync(cancellationToken)).ToDictionary(l => l.Id, l => l.Key);

    private async Task<Guid> RequiredAsync(string key, CancellationToken cancellationToken)
    {
        var level = await _levels.GetAsync(key, cancellationToken);
        return level?.Id
            ?? throw new InvalidOperationException(
                $"The '{key}' scope level is not in the database. The auth module needs the System and Tenant levels; run the scope level seeder (it runs on startup).");
    }
}
