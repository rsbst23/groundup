using GroundUp.Core.Dtos.Scopes;

namespace GroundUp.Core.Abstractions;

/// <summary>
/// The registered scope levels with their database ids. Loaded from the level table once and cached;
/// <c>ScopeLevelSeeder</c> refreshes it after syncing the registrations.
/// </summary>
public interface IScopeLevelRegistry
{
    /// <summary>All levels, ordered by display order.</summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task<IReadOnlyList<ScopeLevelDto>> GetAllAsync(CancellationToken cancellationToken = default);

    /// <summary>The level with this key (case-insensitive), or null.</summary>
    /// <param name="key">The level key (for example "tenant").</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task<ScopeLevelDto?> GetAsync(string key, CancellationToken cancellationToken = default);

    /// <summary>The level with this id, or null.</summary>
    /// <param name="levelId">The level id.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task<ScopeLevelDto?> GetAsync(Guid levelId, CancellationToken cancellationToken = default);

    /// <summary>Drops the cached levels so the next read loads them again.</summary>
    void Invalidate();
}
