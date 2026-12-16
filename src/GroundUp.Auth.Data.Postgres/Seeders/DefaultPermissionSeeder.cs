using GroundUp.Auth.Core.Entities;
using GroundUp.Auth.Core.Permissions;
using GroundUp.Data.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace GroundUp.Auth.Data.Postgres.Seeders;

/// <summary>
/// Seeds the permission definitions of every registered provider on application startup (GU-118).
/// Permissions are global (not tenant-scoped) and identified by their unique <c>Key</c>.
/// <list type="bullet">
///   <item>A definition without a row gets one.</item>
///   <item>A row whose text or metadata differs from its definition is updated (name, description, module,
///   resource, access level, related permissions); the key and id never change, so the policies that hold it
///   keep it.</item>
///   <item>A row no definition lists is left alone and logged once: after an upgrade from before GU-118 the
///   dev environment is reset, and the log says so.</item>
/// </list>
/// Idempotent: running it twice changes nothing.
/// </summary>
public sealed class DefaultPermissionSeeder : IDataSeeder
{
    private readonly AuthDbContext _dbContext;
    private readonly PermissionCatalog _catalog;
    private readonly ILogger<DefaultPermissionSeeder> _logger;

    /// <summary>
    /// Initializes a new instance of <see cref="DefaultPermissionSeeder"/>.
    /// </summary>
    /// <param name="dbContext">The auth database context.</param>
    /// <param name="catalog">The merged definitions of every registered provider.</param>
    /// <param name="logger">Logger for the stale-keys warning.</param>
    public DefaultPermissionSeeder(AuthDbContext dbContext, PermissionCatalog catalog, ILogger<DefaultPermissionSeeder> logger)
    {
        _dbContext = dbContext;
        _catalog = catalog;
        _logger = logger;
    }

    /// <inheritdoc />
    public int Order => 10;

    /// <inheritdoc />
    public async Task SeedAsync(CancellationToken cancellationToken = default)
    {
        var rows = await _dbContext.Permissions.ToListAsync(cancellationToken);
        var byKey = rows.ToDictionary(p => p.Key, StringComparer.OrdinalIgnoreCase);

        // A duplicate key is a startup error reported elsewhere; here the first definition wins
        foreach (var definition in _catalog.All.DistinctBy(d => d.Key, StringComparer.OrdinalIgnoreCase))
        {
            if (byKey.TryGetValue(definition.Key, out var row))
            {
                Update(row, definition);
            }
            else
            {
                _dbContext.Permissions.Add(new Permission
                {
                    Key = definition.Key,
                    Name = definition.Name,
                    Description = definition.Description,
                    Module = definition.Module,
                    Resource = definition.Resource,
                    AccessLevel = definition.AccessLevel,
                    Requires = definition.Requires.ToList()
                });
            }
        }

        if (_dbContext.ChangeTracker.HasChanges())
        {
            await _dbContext.SaveChangesAsync(cancellationToken);
        }

        WarnAboutStaleKeys(rows);
    }

    /// <summary>Copies the definition's text and metadata to the row, touching it only when something differs.</summary>
    private static void Update(Permission row, PermissionDefinition definition)
    {
        if (row.Name != definition.Name) row.Name = definition.Name;
        if (row.Description != definition.Description) row.Description = definition.Description;
        if (row.Module != definition.Module) row.Module = definition.Module;
        if (row.Resource != definition.Resource) row.Resource = definition.Resource;
        if (row.AccessLevel != definition.AccessLevel) row.AccessLevel = definition.AccessLevel;
        if (!row.Requires.SequenceEqual(definition.Requires)) row.Requires = definition.Requires.ToList();
    }

    private void WarnAboutStaleKeys(IEnumerable<Permission> rows)
    {
        var stale = rows.Where(p => _catalog.Find(p.Key) is null).Select(p => p.Key).OrderBy(k => k, StringComparer.Ordinal).ToList();
        if (stale.Count > 0)
        {
            _logger.LogWarning(
                "{Count} stored permission(s) are not defined by any provider: {Keys}. They are left in place. After an upgrade from before GU-118 (one permission key per operation), reset the dev environment with dev-reset.ps1.",
                stale.Count,
                string.Join(", ", stale));
        }
    }
}
