namespace GroundUp.Core.Dtos.Settings;

/// <summary>
/// Request DTO for setting a value at a specific level and scope.
/// Used by the <c>PUT /api/settings/{key}</c> endpoint.
/// </summary>
/// <param name="Value">The serialized setting value to store.</param>
/// <param name="LevelId">The cascade level to set the value at.</param>
/// <param name="ScopeId">
/// The specific entity at the level (e.g., TenantId). At the System level null (or the System
/// scope id); every other level needs one.
/// </param>
public record SetSettingValueDto(
    string Value,
    Guid LevelId,
    Guid? ScopeId);
