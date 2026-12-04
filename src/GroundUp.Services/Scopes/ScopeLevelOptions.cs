using GroundUp.Core.Scopes;

namespace GroundUp.Services.Scopes;

/// <summary>
/// The levels registered in code. System is always present; Tenant is present unless the application
/// calls <see cref="ScopeLevelBuilder.WithoutTenantLevel"/>. Configure through
/// <see cref="ScopesServiceCollectionExtensions.AddGroundUpScopes"/>.
/// </summary>
public sealed class ScopeLevelOptions
{
    /// <summary>The System level as GroundUp registers it.</summary>
    public static readonly ScopeLevelDefinition SystemLevel = new(
        ScopeLevelKeys.System, "System", ParentKey: null, InheritsRoles: false, AllowsNesting: false, DisplayOrder: 0,
        Description: "The whole application; it has exactly one scope.");

    /// <summary>The Tenant level as GroundUp registers it.</summary>
    public static readonly ScopeLevelDefinition TenantLevel = new(
        ScopeLevelKeys.Tenant, "Tenant", ScopeLevelKeys.System, InheritsRoles: true, AllowsNesting: true, DisplayOrder: 1,
        Description: "An organization; a child tenant inherits from its parent.");

    /// <summary>Whether the Tenant level is registered (default true).</summary>
    public bool IncludeTenantLevel { get; set; } = true;

    /// <summary>The application's own levels, in registration order.</summary>
    public List<ScopeLevelDefinition> ApplicationLevels { get; } = [];

    /// <summary>
    /// Every registered level, parents before children (System first). Display order follows that
    /// order. Levels whose parent is not registered (a validation error) come last.
    /// </summary>
    public IReadOnlyList<ScopeLevelDefinition> GetDefinitions()
    {
        var all = new List<ScopeLevelDefinition> { SystemLevel };
        if (IncludeTenantLevel)
        {
            all.Add(TenantLevel);
        }

        all.AddRange(ApplicationLevels);

        // Parents first: repeatedly take the levels whose parent is already placed
        var ordered = new List<ScopeLevelDefinition>();
        var placed = new HashSet<string>(StringComparer.Ordinal);
        var remaining = new List<ScopeLevelDefinition>(all);
        bool progress;
        do
        {
            progress = false;
            foreach (var level in remaining.ToList())
            {
                if (level.ParentKey is null || placed.Contains(level.ParentKey))
                {
                    ordered.Add(level);
                    placed.Add(level.Key);
                    remaining.Remove(level);
                    progress = true;
                }
            }
        }
        while (progress && remaining.Count > 0);

        ordered.AddRange(remaining);
        return ordered.Select((level, index) => level with { DisplayOrder = index }).ToList();
    }
}
