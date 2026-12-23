using GroundUp.Core.Abstractions;
using GroundUp.Core.Dtos.Settings;
using GroundUp.Core.Enums;
using GroundUp.Core.Scopes;
using GroundUp.Data.Abstractions;
using GroundUp.Security.Core.Configuration;

namespace GroundUp.Security;

/// <summary>
/// Defines each secured type's mode and recompute settings on startup (GU-40, G6), with the setup's defaults, changeable
/// at the system, at an organization and at the type's own level. Idempotent. Order 40: after the auth settings.
/// </summary>
public sealed class SecuritySettingsSeeder : IDataSeeder
{
    private readonly SecurityOptions _options;
    private readonly ISettingsService _settings;

    /// <summary>Initializes a new instance of the <see cref="SecuritySettingsSeeder"/> class.</summary>
    public SecuritySettingsSeeder(SecurityOptions options, ISettingsService settings)
    {
        _options = options;
        _settings = settings;
    }

    /// <inheritdoc />
    public int Order => 40;

    /// <inheritdoc />
    public async Task SeedAsync(CancellationToken cancellationToken = default)
    {
        foreach (var type in _options.SecuredTypes)
        {
            IReadOnlyList<string> levels = new[] { ScopeLevelKeys.System, ScopeLevelKeys.Tenant, type.ScopeLevelKey }.Distinct().ToList();
            await _settings.EnsureDefinitionAsync(new EnsureSettingDefinitionRequest(
                Key: SecuritySettingKeys.Mode(type),
                DataType: SettingDataType.String,
                DefaultValue: type.DefaultMode.ToString(),
                DisplayName: $"Record access: {type.ItemType}",
                Description: $"Who sees {type.ItemType} records: Off (everyone with the feature permission), Implied (everyone unless a grant denies it), or Explicit (only through a grant; records outside any container stay visible).",
                Category: "Security",
                GroupKey: SecuritySettingKeys.Group,
                GroupDisplayName: "Object-level security",
                AllowedLevelKeys: levels,
                RegexPattern: "^(Off|Implied|Explicit)$",
                ValidationMessage: "Off, Implied or Explicit."),
                cancellationToken);
            await _settings.EnsureDefinitionAsync(new EnsureSettingDefinitionRequest(
                Key: SecuritySettingKeys.Recompute(type),
                DataType: SettingDataType.String,
                DefaultValue: type.DefaultRecompute.ToString(),
                DisplayName: $"Grant changes: {type.ItemType}",
                Description: $"When grant changes for {type.ItemType} records count: Immediate (at once), or Deferred (they wait until someone applies them together).",
                Category: "Security",
                GroupKey: SecuritySettingKeys.Group,
                GroupDisplayName: "Object-level security",
                AllowedLevelKeys: levels,
                RegexPattern: "^(Immediate|Deferred)$",
                ValidationMessage: "Immediate or Deferred."),
                cancellationToken);
        }
    }
}
