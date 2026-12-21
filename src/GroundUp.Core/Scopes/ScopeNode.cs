namespace GroundUp.Core.Scopes;

/// <summary>
/// One entry of a <see cref="ScopeChain"/>.
/// </summary>
/// <param name="Scope">The scope.</param>
/// <param name="LevelKey">The key of its level (for example "tenant").</param>
/// <param name="Name">Display name.</param>
/// <param name="Parent">The parent scope; null only for System.</param>
/// <param name="Key">The scope's key at its level (GU-117), as <see cref="ScopeNodeInfo.Key"/>; null without one.</param>
/// <param name="Tags">Labels the level gives the scope, as <see cref="ScopeNodeInfo.Tags"/> (an enterprise organization's
/// <c>enterprise</c>, GU-69); null without any.</param>
public sealed record ScopeNode(ScopeRef Scope, string LevelKey, string Name, ScopeRef? Parent, string? Key = null, IReadOnlyList<string>? Tags = null);
