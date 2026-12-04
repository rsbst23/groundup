using GroundUp.Core.Dtos.Scopes;
using GroundUp.Core.Scopes;

namespace GroundUp.Data.Abstractions;

/// <summary>
/// Data access for the level table (<see cref="Core.Entities.Scopes.ScopeLevel"/>).
/// </summary>
public interface IScopeLevelRepository
{
    /// <summary>All levels, ordered by display order then key.</summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task<IReadOnlyList<ScopeLevelDto>> GetAllAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Makes the table match the registrations: inserts missing levels and updates name, description,
    /// parent, flags and display order where they differ, in one transaction. Rows without a
    /// registration are left alone and reported. <paramref name="definitions"/> must be ordered so a
    /// parent comes before its children.
    /// </summary>
    /// <param name="definitions">The registered levels, parents first.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>What the sync changed.</returns>
    Task<ScopeLevelSyncResult> SyncAsync(
        IReadOnlyList<ScopeLevelDefinition> definitions, CancellationToken cancellationToken = default);
}

/// <summary>The outcome of <see cref="IScopeLevelRepository.SyncAsync"/>.</summary>
/// <param name="Inserted">Keys of the levels created.</param>
/// <param name="Updated">Keys of the levels changed.</param>
/// <param name="Unregistered">Keys of table rows with no registration (left alone).</param>
public sealed record ScopeLevelSyncResult(
    IReadOnlyList<string> Inserted,
    IReadOnlyList<string> Updated,
    IReadOnlyList<string> Unregistered);
