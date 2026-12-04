using GroundUp.Core.Abstractions;
using GroundUp.Data.Abstractions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace GroundUp.Services.Scopes;

/// <summary>
/// Syncs the levels registered in code to the level table at startup (Order 1, before every seeder
/// that refers to a level), then refreshes <see cref="IScopeLevelRegistry"/>.
/// </summary>
public sealed class ScopeLevelSeeder : IDataSeeder
{
    private readonly IOptions<ScopeLevelOptions> _options;
    private readonly IScopeLevelRepository _repository;
    private readonly IScopeLevelRegistry _registry;
    private readonly ILogger<ScopeLevelSeeder> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="ScopeLevelSeeder"/> class.
    /// </summary>
    /// <param name="options">The registered levels.</param>
    /// <param name="repository">Writes the level table.</param>
    /// <param name="registry">Refreshed after the sync.</param>
    /// <param name="logger">Logger.</param>
    public ScopeLevelSeeder(
        IOptions<ScopeLevelOptions> options,
        IScopeLevelRepository repository,
        IScopeLevelRegistry registry,
        ILogger<ScopeLevelSeeder> logger)
    {
        _options = options;
        _repository = repository;
        _registry = registry;
        _logger = logger;
    }

    /// <inheritdoc />
    public int Order => 1;

    /// <inheritdoc />
    public async Task SeedAsync(CancellationToken cancellationToken = default)
    {
        var result = await _repository.SyncAsync(_options.Value.GetDefinitions(), cancellationToken);
        _registry.Invalidate();

        if (result.Inserted.Count > 0)
        {
            _logger.LogInformation("Scope levels created: {LevelKeys}", string.Join(", ", result.Inserted));
        }

        if (result.Updated.Count > 0)
        {
            _logger.LogInformation("Scope levels updated: {LevelKeys}", string.Join(", ", result.Updated));
        }

        if (result.Unregistered.Count > 0)
        {
            _logger.LogWarning(
                "Scope levels in the database are not registered in code and were left alone: {LevelKeys}",
                string.Join(", ", result.Unregistered));
        }
    }
}
