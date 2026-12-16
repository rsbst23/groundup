namespace GroundUp.Auth.Core.Permissions;

/// <summary>
/// Every permission of every registered <see cref="IPermissionDefinitionProvider"/>, merged once
/// (GU-118). The seeder, the catalogue API and the startup check read it. It lives in Core because
/// the seeder, in the data layer, may not depend on the services layer.
/// <para>
/// Building it never throws: a duplicate key keeps its first definition and shows up in
/// <see cref="Problems"/>, so the startup check can name every problem at once.
/// </para>
/// </summary>
public sealed class PermissionCatalog
{
    private readonly Dictionary<string, PermissionDefinition> _byKey = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Initializes a new instance of <see cref="PermissionCatalog"/>.
    /// </summary>
    /// <param name="providers">The registered providers.</param>
    public PermissionCatalog(IEnumerable<IPermissionDefinitionProvider> providers)
    {
        ArgumentNullException.ThrowIfNull(providers);
        var all = providers.SelectMany(p => p.GetDefinitions()).ToList();
        foreach (var definition in all.Where(d => !string.IsNullOrWhiteSpace(d.Key)))
        {
            _byKey.TryAdd(definition.Key, definition);
        }

        All = all;
        Problems = PermissionConvention.ValidateAll(all);
        SystemOnlyKeys = new HashSet<string>(
            all.Where(d => d.SystemOnly && !string.IsNullOrWhiteSpace(d.Key)).Select(d => d.Key),
            StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>
    /// The keys only the system (System Admin) may hold (GU-96): never listed in a tenant's catalogue and
    /// never allowed in a tenant policy. From the definitions' <see cref="PermissionDefinition.SystemOnly"/>
    /// flag. Empty today: a key is added when something enforces it, and the first System-only one fills this.
    /// </summary>
    public IReadOnlySet<string> SystemOnlyKeys { get; }

    /// <summary>Whether <paramref name="key"/> is System-only (compared without regard to case).</summary>
    /// <param name="key">The permission key.</param>
    public bool IsSystemOnly(string key) => SystemOnlyKeys.Contains(key);

    /// <summary>Every definition, in provider order.</summary>
    public IReadOnlyList<PermissionDefinition> All { get; }

    /// <summary>What <see cref="PermissionConvention.ValidateAll"/> found; empty when the catalogue is sound.</summary>
    public IReadOnlyList<string> Problems { get; }

    /// <summary>Whether <see cref="Problems"/> is empty.</summary>
    public bool IsValid => Problems.Count == 0;

    /// <summary>The definition of <paramref name="key"/> (compared without regard to case), or null.</summary>
    /// <param name="key">The permission key.</param>
    public PermissionDefinition? Find(string key) => _byKey.GetValueOrDefault(key);
}
