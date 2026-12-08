namespace GroundUp.Auth.Core.Dtos;

/// <summary>
/// A scope named by a caller (GU-105 design §8.1: <c>?level=&amp;scope=</c>), for an operation at a
/// scope other than the current one. It must be the current scope or below it.
/// </summary>
/// <param name="LevelKey">The scope's level key, for example <c>workspace</c>.</param>
/// <param name="ScopeId">The scope.</param>
public sealed record ScopeTargetDto(string LevelKey, Guid ScopeId);
