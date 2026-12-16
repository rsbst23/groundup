namespace GroundUp.Core.Dtos.Settings;

/// <summary>
/// One scope of a setting's tree (GU-91): the value set there, the effective value and where it comes
/// from, and what the caller may do there.
/// </summary>
/// <param name="LevelId">The level id (for a write).</param>
/// <param name="LevelKey">The level key, for example "team".</param>
/// <param name="ScopeId">The scope id.</param>
/// <param name="Name">The scope's name.</param>
/// <param name="HasValue">Whether a value is set at this scope.</param>
/// <param name="Value">The value set here; null when none, when secret, or when the caller may not read here.</param>
/// <param name="ValueId">The stored value's id (for a delete); null when none.</param>
/// <param name="EffectiveValue">The value that applies here (masked when secret; null when the caller may not read here).</param>
/// <param name="SourceLevelKey">Where the effective value comes from; null for the definition default.</param>
/// <param name="SourceScopeId">Where the effective value comes from; null for the definition default.</param>
/// <param name="CanRead">Whether the caller may read settings here.</param>
/// <param name="CanEdit">Whether the caller may set the value here (the update right).</param>
/// <param name="CanDelete">Whether the caller may clear the value here (the delete right; a separate right from <paramref name="CanEdit"/>).</param>
/// <param name="LevelAllowed">Whether the setting can be set at this level at all.</param>
/// <param name="CanHaveChildren">Whether scopes can sit under this one (the client finds an empty branch when it opens it).</param>
/// <param name="Key">The scope's key at its level, for links to it (GU-117); null for System and levels without keys.</param>
public sealed record SettingNodeDto(
    Guid LevelId,
    string LevelKey,
    Guid ScopeId,
    string Name,
    bool HasValue,
    string? Value,
    Guid? ValueId,
    string? EffectiveValue,
    string? SourceLevelKey,
    Guid? SourceScopeId,
    bool CanRead,
    bool CanEdit,
    bool CanDelete,
    bool LevelAllowed,
    bool CanHaveChildren,
    string? Key = null);