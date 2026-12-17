using GroundUp.Auth.Core.Permissions;
using GroundUp.Core.Scopes;

namespace GroundUp.Auth.Core.Roles;

/// <summary>
/// Every role of every registered <see cref="IBuiltInRoleProvider"/> (GU-113), merged once. It lives in
/// Core because the seeder, in the data layer, may not depend on the services layer. Building it never
/// throws: problems are collected so a start can name them all.
/// </summary>
public sealed class BuiltInRoleCatalog
{
    /// <summary>The longest role name the database holds.</summary>
    public const int MaxNameLength = 200;

    /// <summary>The longest description the database holds.</summary>
    public const int MaxDescriptionLength = 1000;

    /// <summary>
    /// Initializes a new instance of <see cref="BuiltInRoleCatalog"/>.
    /// </summary>
    /// <param name="providers">The registered providers; none is fine.</param>
    public BuiltInRoleCatalog(IEnumerable<IBuiltInRoleProvider> providers)
    {
        ArgumentNullException.ThrowIfNull(providers);
        All = providers.SelectMany(p => p.GetDefinitions()).ToList();
        Problems = CheckShape(All);
    }

    /// <summary>Every definition, in provider order.</summary>
    public IReadOnlyList<BuiltInRoleDefinition> All { get; }

    /// <summary>What is wrong with the definitions themselves; empty when sound.</summary>
    public IReadOnlyList<string> Problems { get; }

    /// <summary>
    /// What is wrong with the definitions against the permission catalogue and the registered levels: an
    /// unknown permission, an unknown level, a System-only permission in a role below System.
    /// </summary>
    /// <param name="permissions">The permission catalogue.</param>
    /// <param name="levelKeys">The keys of the registered scope levels.</param>
    public IReadOnlyList<string> ValidateAgainst(PermissionCatalog permissions, IReadOnlyCollection<string> levelKeys)
    {
        ArgumentNullException.ThrowIfNull(permissions);
        ArgumentNullException.ThrowIfNull(levelKeys);
        var problems = new List<string>();
        foreach (var role in All.Where(r => r.PermissionKeys is not null))
        {
            if (!levelKeys.Contains(role.AssignableLevelKey, StringComparer.Ordinal))
            {
                problems.Add($"{role.Name}: the level '{role.AssignableLevelKey}' is not registered.");
            }

            foreach (var key in role.PermissionKeys)
            {
                var definition = permissions.Find(key);
                if (definition is null)
                {
                    problems.Add($"{role.Name}: the permission '{key}' is not in the permission catalogue.");
                }
                else if (definition.SystemOnly && role.AssignableLevelKey != ScopeLevelKeys.System)
                {
                    problems.Add($"{role.Name}: the permission '{key}' is System-only and the role is assigned below System.");
                }
            }
        }

        return problems;
    }

    private static List<string> CheckShape(IReadOnlyList<BuiltInRoleDefinition> definitions)
    {
        var problems = new List<string>();
        foreach (var role in definitions)
        {
            if (string.IsNullOrWhiteSpace(role.Name) || role.Name.Length > MaxNameLength)
            {
                problems.Add($"A built-in role needs a name of 1 to {MaxNameLength} characters (found '{role.Name}').");
            }

            if (string.IsNullOrWhiteSpace(role.Description) || role.Description.Length > MaxDescriptionLength)
            {
                problems.Add($"{role.Name}: the description needs 1 to {MaxDescriptionLength} characters.");
            }

            if (string.IsNullOrWhiteSpace(role.AssignableLevelKey))
            {
                problems.Add($"{role.Name}: the assignable level is missing.");
            }

            if (role.PermissionKeys is null || role.PermissionKeys.Count == 0)
            {
                problems.Add($"{role.Name}: a role needs at least one permission.");
                continue;
            }

            foreach (var key in role.PermissionKeys.Where(k => !PermissionConvention.IsValidKey(k)))
            {
                problems.Add($"{role.Name}: '{key}' is not a valid permission key.");
            }

            foreach (var key in role.PermissionKeys.GroupBy(k => k, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1))
            {
                problems.Add($"{role.Name}: the permission '{key.Key}' is listed twice.");
            }
        }

        foreach (var name in definitions.Where(d => !string.IsNullOrWhiteSpace(d.Name))
                     .GroupBy(d => d.Name, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1))
        {
            problems.Add($"The built-in role '{name.Key}' is defined twice.");
        }

        return problems;
    }
}
