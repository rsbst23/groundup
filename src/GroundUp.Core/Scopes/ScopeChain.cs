namespace GroundUp.Core.Scopes;

/// <summary>
/// A scope and every scope above it, most specific first, ending at System. For example
/// Case 1042 → Acme West → Acme → System.
/// </summary>
/// <param name="Nodes">The scopes, most specific first; never empty, the last one is System.</param>
public sealed record ScopeChain(IReadOnlyList<ScopeNode> Nodes)
{
    /// <summary>The scope the chain starts at.</summary>
    public ScopeNode Scope => Nodes[0];

    /// <summary>
    /// The nearest Tenant scope in the chain (the scope itself when it is a tenant), or null when the
    /// chain has none (an application without a Tenant level, or the System scope).
    /// </summary>
    public ScopeNode? OwningTenant => Nodes.FirstOrDefault(n => n.LevelKey == ScopeLevelKeys.Tenant);
}
