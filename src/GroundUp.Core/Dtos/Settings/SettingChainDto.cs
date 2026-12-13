namespace GroundUp.Core.Dtos.Settings;

/// <summary>
/// A setting along the request's scope chain (GU-91, <c>GET /api/settings/{key}/values</c>): its
/// definition and one node per scope from System down to the request's scope.
/// </summary>
/// <param name="Definition">The setting's definition.</param>
/// <param name="Chain">System first, the request's scope last.</param>
public sealed record SettingChainDto(SettingDefinitionDto Definition, IReadOnlyList<SettingNodeDto> Chain);