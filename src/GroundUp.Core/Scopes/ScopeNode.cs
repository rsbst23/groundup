namespace GroundUp.Core.Scopes;

/// <summary>
/// One entry of a <see cref="ScopeChain"/>.
/// </summary>
/// <param name="Scope">The scope.</param>
/// <param name="LevelKey">The key of its level (for example "tenant").</param>
/// <param name="Name">Display name.</param>
/// <param name="Parent">The parent scope; null only for System.</param>
public sealed record ScopeNode(ScopeRef Scope, string LevelKey, string Name, ScopeRef? Parent);
