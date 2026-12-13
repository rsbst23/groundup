using GroundUp.Core.Entities.Scopes;
using GroundUp.Core.Entities.Settings;
using GroundUp.Core.Enums;
using GroundUp.Core.Scopes;
using GroundUp.Data.Abstractions;
using ProjectTracker.Api.Data;
using ProjectTracker.Api.Scopes;
using Microsoft.EntityFrameworkCore;

namespace ProjectTracker.Api.Dev;

/// <summary>
/// Development only (GU-91): a <c>demo</c> group with one setting per data type, options, several
/// options, a secret and a read-only setting, allowed at System, Tenant and Workspace, so the settings
/// pages and every editor can be tried without SQL. Creates what is missing; never changes a setting
/// that exists (an admin may have edited it).
/// <para>
/// Writes through <see cref="ProjectTrackerDbContext"/>, as <see cref="DevSettingsSeeder"/> does: seeders run
/// without a signed-in user, and the definition fields (options, read-only, several values) go beyond
/// what <c>EnsureDefinitionAsync</c> takes.
/// </para>
/// </summary>
public sealed class DemoSettingsSeeder : IDataSeeder
{
    /// <summary>The demo group's key.</summary>
    public const string GroupKey = "demo";

    private readonly ProjectTrackerDbContext _dbContext;
    private readonly ILogger<DemoSettingsSeeder> _logger;

    /// <summary>Initializes a new instance of <see cref="DemoSettingsSeeder"/>.</summary>
    public DemoSettingsSeeder(ProjectTrackerDbContext dbContext, ILogger<DemoSettingsSeeder> logger)
    {
        _dbContext = dbContext;
        _logger = logger;
    }

    /// <inheritdoc />
    /// <remarks>After the levels (100), next to <see cref="DevSettingsSeeder"/>.</remarks>
    public int Order => 115;

    /// <summary>The demo settings, in display order.</summary>
    internal static IReadOnlyList<SettingDefinition> Definitions()
    {
        SettingDefinition[] definitions =
        [
        Demo("demo.text", SettingDataType.String, "Text", "Free text, letters and spaces, at most 50 characters.", "hello",
            d => { d.MaxLength = 50; d.RegexPattern = "^[A-Za-z ]*$"; d.ValidationMessage = "Letters and spaces only."; }),
        Demo("demo.count", SettingDataType.Int, "Count", "How many items each page shows.", "1",
            d => { d.MinValue = "0"; d.MaxValue = "100"; }),
        Demo("demo.big-number", SettingDataType.Long, "Big number", "A whole number too large for an Int.", "9000000000"),
        Demo("demo.ratio", SettingDataType.Decimal, "Ratio", "A number with decimals, 0 to 1.", "0.5",
            d => { d.MinValue = "0"; d.MaxValue = "1"; }),
        Demo("demo.enabled", SettingDataType.Bool, "Enabled", "A switch.", "false"),
        Demo("demo.start-date", SettingDataType.Date, "Start date", "A date.", "2026-01-01"),
        Demo("demo.reminder-at", SettingDataType.DateTime, "Reminder at", "A date and time (UTC).", "2026-01-01T09:00:00Z"),
        Demo("demo.layout", SettingDataType.Json, "Layout", "JSON, checked as you type.", "{\"columns\":3}"),
        Demo("demo.color", SettingDataType.String, "Color", "One of a few options.", "green",
            d => Options(d, ("red", "Red"), ("green", "Green"), ("blue", "Blue"))),
        Demo("demo.channels", SettingDataType.String, "Channels", "Several options at once.", "[\"email\"]",
            d => { d.AllowMultiple = true; Options(d, ("email", "Email"), ("sms", "SMS"), ("push", "Push")); }),
        Demo("demo.api-key", SettingDataType.String, "API key", "A secret: never shown, only replaced or cleared.", null,
            d => d.IsSecret = true),
        Demo("demo.locked", SettingDataType.String, "Locked", "Read-only: set by the application, shown but not editable.", "standard",
            d => d.IsReadOnly = true),
        ];
        for (var i = 0; i < definitions.Length; i++)
        {
            definitions[i].DisplayOrder = i + 1;
        }

        return definitions;
    }

    /// <inheritdoc />
    public async Task SeedAsync(CancellationToken cancellationToken = default)
    {
        var levels = await _dbContext.Set<ScopeLevel>()
            .Where(l => l.Key == ScopeLevelKeys.System || l.Key == ScopeLevelKeys.Tenant || l.Key == WorkspaceScopeHierarchy.Key)
            .Select(l => l.Id)
            .ToListAsync(cancellationToken);
        if (levels.Count < 3)
        {
            _logger.LogWarning("The System, Tenant and Workspace levels do not exist yet; the demo settings were not seeded");
            return;
        }

        var group = await _dbContext.Set<SettingGroup>().FirstOrDefaultAsync(g => g.Key == GroupKey, cancellationToken);
        if (group is null)
        {
            group = new SettingGroup { Key = GroupKey, DisplayName = "Demo", Description = "One setting of each kind, to try the settings pages.", DisplayOrder = 900 };
            _dbContext.Set<SettingGroup>().Add(group);
        }

        var existing = await _dbContext.Set<SettingDefinition>()
            .Where(d => d.Key.StartsWith("demo."))
            .Select(d => d.Key)
            .ToListAsync(cancellationToken);
        var added = 0;
        foreach (var definition in Definitions().Where(d => !existing.Contains(d.Key)))
        {
            definition.Group = group;
            foreach (var levelId in levels)
            {
                definition.AllowedLevels.Add(new SettingDefinitionLevel { LevelId = levelId });
            }

            _dbContext.Set<SettingDefinition>().Add(definition);
            added++;
        }

        if (added > 0 || _dbContext.ChangeTracker.HasChanges())
        {
            await _dbContext.SaveChangesAsync(cancellationToken);
            _logger.LogInformation("Development: {Count} demo settings added", added);
        }
    }

    private static SettingDefinition Demo(
        string key, SettingDataType dataType, string name, string description, string? defaultValue,
        Action<SettingDefinition>? configure = null)
    {
        var definition = new SettingDefinition
        {
            Key = key,
            DataType = dataType,
            DisplayName = name,
            Description = description,
            DefaultValue = defaultValue
        };
        configure?.Invoke(definition);
        return definition;
    }

    private static void Options(SettingDefinition definition, params (string Value, string Label)[] options)
    {
        var order = 0;
        foreach (var (value, label) in options)
        {
            definition.Options.Add(new SettingOption { Value = value, Label = label, DisplayOrder = order++ });
        }
    }
}
