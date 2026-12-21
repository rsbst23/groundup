using GroundUp.Core.Entities.Scopes;
using GroundUp.Core.Entities.Settings;
using GroundUp.Core.Scopes;
using Microsoft.EntityFrameworkCore;

namespace ProjectTracker.Api.Data;

/// <summary>
/// Writes System-level setting values for Project Tracker's seeders. Each value is written only when the System level
/// has no value or an empty one, so a value an admin set is kept. Writes through <see cref="ProjectTrackerDbContext"/>:
/// the settings service is behind the permission proxy, and seeders run without a signed-in user.
/// </summary>
public static class SystemSettingSeeding
{
    /// <summary>
    /// Writes each value at System where none is set. Logs a warning and stops when the System level does not exist
    /// yet, and skips a setting whose definition does not exist yet.
    /// </summary>
    /// <param name="dbContext">The database context.</param>
    /// <param name="values">The setting keys and their System-level values.</param>
    /// <param name="logger">Where to log what was seeded.</param>
    /// <param name="label">How the log names the values (for example "Development").</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    public static async Task SeedAsync(
        ProjectTrackerDbContext dbContext,
        IReadOnlyList<(string Key, string Value)> values,
        ILogger logger,
        string label,
        CancellationToken cancellationToken = default)
    {
        var systemLevel = await dbContext.Set<ScopeLevel>()
            .FirstOrDefaultAsync(l => l.Key == ScopeLevelKeys.System, cancellationToken);
        if (systemLevel is null)
        {
            logger.LogWarning("The System level does not exist yet; the {Label} settings were not seeded", label);
            return;
        }

        foreach (var (key, value) in values)
        {
            await SeedOneAsync(dbContext, systemLevel.Id, key, value, logger, label, cancellationToken);
        }
    }

    private static async Task SeedOneAsync(
        ProjectTrackerDbContext dbContext, Guid systemLevelId, string key, string seeded, ILogger logger, string label,
        CancellationToken cancellationToken)
    {
        var definition = await dbContext.Set<SettingDefinition>()
            .FirstOrDefaultAsync(d => d.Key == key, cancellationToken);
        if (definition is null)
        {
            logger.LogWarning("The {Setting} setting does not exist yet; its {Label} value was not seeded", key, label);
            return;
        }

        var value = await dbContext.Set<SettingValue>()
            .FirstOrDefaultAsync(
                v => v.SettingDefinitionId == definition.Id && v.LevelId == systemLevelId && v.ScopeId == ScopeIds.System,
                cancellationToken);
        if (value is not null && !string.IsNullOrWhiteSpace(value.Value))
        {
            return;
        }

        if (value is null)
        {
            dbContext.Set<SettingValue>().Add(new SettingValue
            {
                SettingDefinitionId = definition.Id,
                LevelId = systemLevelId,
                ScopeId = ScopeIds.System,
                Value = seeded
            });
        }
        else
        {
            value.Value = seeded;
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        logger.LogInformation("{Label}: {Setting} set to {Value}", label, key, seeded);
    }
}
