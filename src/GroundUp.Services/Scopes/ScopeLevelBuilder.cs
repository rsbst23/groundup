using GroundUp.Core.Scopes;

namespace GroundUp.Services.Scopes;

/// <summary>
/// Registers an application's levels: <c>services.AddGroundUpScopes(l => l.AddLevel("workspace", "Workspace", parentKey: "tenant", inheritsRoles: false))</c>.
/// </summary>
public sealed class ScopeLevelBuilder
{
    private readonly ScopeLevelOptions _options;

    internal ScopeLevelBuilder(ScopeLevelOptions options)
    {
        _options = options;
    }

    /// <summary>
    /// Adds a level below an existing one.
    /// </summary>
    /// <param name="key">Stable key: lower case letters, digits and hyphens, starting with a letter.</param>
    /// <param name="name">Display name.</param>
    /// <param name="parentKey">The parent level's key ("system", "tenant", or an application level).</param>
    /// <param name="inheritsRoles">Whether roles held at the parent scope also count at this level.</param>
    /// <param name="allowsNesting">Whether a scope's parent may be a scope of this same level.</param>
    /// <param name="description">Optional description.</param>
    /// <returns>The builder, for chaining.</returns>
    public ScopeLevelBuilder AddLevel(
        string key,
        string name,
        string parentKey,
        bool inheritsRoles,
        bool allowsNesting = false,
        string? description = null)
    {
        _options.ApplicationLevels.Add(new ScopeLevelDefinition(
            key, name, parentKey, inheritsRoles, allowsNesting, DisplayOrder: 0, description));
        return this;
    }

    /// <summary>
    /// Leaves out the Tenant level, for an application without multi-tenancy.
    /// </summary>
    /// <returns>The builder, for chaining.</returns>
    public ScopeLevelBuilder WithoutTenantLevel()
    {
        _options.IncludeTenantLevel = false;
        return this;
    }
}
