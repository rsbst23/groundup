using GroundUp.Core.Abstractions;
using GroundUp.Core.Dtos.Scopes;
using GroundUp.Data.Abstractions;
using Microsoft.Extensions.DependencyInjection;

namespace GroundUp.Services.Scopes;

/// <summary>
/// Singleton <see cref="IScopeLevelRegistry"/>: loads the level table on first use (through a scoped
/// <see cref="IScopeLevelRepository"/>) and keeps it until <see cref="Invalidate"/>. An empty table is
/// not cached, so a read before the levels are synced does not stick.
/// </summary>
public sealed class ScopeLevelRegistry : IScopeLevelRegistry
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly SemaphoreSlim _loadLock = new(1, 1);
    private volatile IReadOnlyList<ScopeLevelDto>? _levels;

    /// <summary>
    /// Initializes a new instance of the <see cref="ScopeLevelRegistry"/> class.
    /// </summary>
    /// <param name="scopeFactory">Creates a scope to read the level table.</param>
    public ScopeLevelRegistry(IServiceScopeFactory scopeFactory)
    {
        _scopeFactory = scopeFactory;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<ScopeLevelDto>> GetAllAsync(CancellationToken cancellationToken = default)
    {
        var levels = _levels;
        if (levels is not null)
        {
            return levels;
        }

        await _loadLock.WaitAsync(cancellationToken);
        try
        {
            if (_levels is not null)
            {
                return _levels;
            }

            using var scope = _scopeFactory.CreateScope();
            var repository = scope.ServiceProvider.GetRequiredService<IScopeLevelRepository>();
            var loaded = await repository.GetAllAsync(cancellationToken);
            if (loaded.Count > 0)
            {
                _levels = loaded;
            }

            return loaded;
        }
        finally
        {
            _loadLock.Release();
        }
    }

    /// <inheritdoc />
    public async Task<ScopeLevelDto?> GetAsync(string key, CancellationToken cancellationToken = default)
    {
        var levels = await GetAllAsync(cancellationToken);
        return levels.FirstOrDefault(l => string.Equals(l.Key, key, StringComparison.OrdinalIgnoreCase));
    }

    /// <inheritdoc />
    public async Task<ScopeLevelDto?> GetAsync(Guid levelId, CancellationToken cancellationToken = default)
    {
        var levels = await GetAllAsync(cancellationToken);
        return levels.FirstOrDefault(l => l.Id == levelId);
    }

    /// <inheritdoc />
    public void Invalidate() => _levels = null;
}
