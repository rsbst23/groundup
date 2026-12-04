using GroundUp.Core.Entities.Scopes;

namespace GroundUp.Core.Entities.Settings;

/// <summary>
/// Junction entity declaring which levels a setting definition
/// can be overridden at. Unique on
/// (<see cref="SettingDefinitionId"/>, <see cref="LevelId"/>).
/// </summary>
public sealed class SettingDefinitionLevel : BaseEntity
{
    /// <summary>Foreign key to the <see cref="Settings.SettingDefinition"/>.</summary>
    public Guid SettingDefinitionId { get; set; }

    /// <summary>Navigation to the setting definition.</summary>
    public SettingDefinition SettingDefinition { get; set; } = null!;

    /// <summary>Foreign key to the <see cref="ScopeLevel"/>.</summary>
    public Guid LevelId { get; set; }

    /// <summary>Navigation to the level.</summary>
    public ScopeLevel Level { get; set; } = null!;
}
