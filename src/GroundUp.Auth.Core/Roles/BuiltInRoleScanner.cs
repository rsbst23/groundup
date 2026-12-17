using System.Reflection;
using GroundUp.Auth.Core.Permissions;

namespace GroundUp.Auth.Core.Roles;

/// <summary>
/// Finds the <see cref="IBuiltInRoleProvider"/> implementations in assemblies (GU-113), so an
/// application's unit tests can check every provider of the project without anyone listing a new one.
/// </summary>
public static class BuiltInRoleScanner
{
    /// <summary>
    /// Creates every public, concrete provider found in <paramref name="assemblies"/> and validates the
    /// roles against <paramref name="permissions"/>. The levels are not known here, so a role's level is
    /// checked at startup by the seeder.
    /// </summary>
    /// <param name="assemblies">The assemblies to search.</param>
    /// <param name="permissions">The permission catalogue the roles' keys must be in.</param>
    public static BuiltInRoleScan Scan(IEnumerable<Assembly> assemblies, PermissionCatalog permissions)
    {
        ArgumentNullException.ThrowIfNull(assemblies);
        ArgumentNullException.ThrowIfNull(permissions);
        var providers = new List<IBuiltInRoleProvider>();
        var problems = new List<string>();
        var types = assemblies
            .Distinct()
            .SelectMany(SafeGetTypes)
            .Where(t => t is { IsClass: true, IsAbstract: false, IsPublic: true } && typeof(IBuiltInRoleProvider).IsAssignableFrom(t))
            .OrderBy(t => t.FullName, StringComparer.Ordinal);
        foreach (var type in types)
        {
            if (type.GetConstructor(Type.EmptyTypes) is null)
            {
                problems.Add($"{type.FullName}: a built-in role provider needs a public parameterless constructor, so tests can create it.");
                continue;
            }

            providers.Add((IBuiltInRoleProvider)Activator.CreateInstance(type)!);
        }

        var catalog = new BuiltInRoleCatalog(providers);
        problems.AddRange(catalog.Problems);
        // Every level key is accepted here: only startup knows the registered levels
        problems.AddRange(catalog.ValidateAgainst(permissions, catalog.All.Select(r => r.AssignableLevelKey).ToList()));
        return new BuiltInRoleScan(providers, problems);
    }

    private static IEnumerable<Type> SafeGetTypes(Assembly assembly)
    {
        try
        {
            return assembly.GetTypes();
        }
        catch (ReflectionTypeLoadException ex)
        {
            return ex.Types.Where(t => t is not null)!;
        }
    }
}

/// <summary>What <see cref="BuiltInRoleScanner.Scan"/> found.</summary>
/// <param name="Providers">The providers that were created.</param>
/// <param name="Problems">Everything wrong with them or their roles; empty when sound.</param>
public sealed record BuiltInRoleScan(IReadOnlyList<IBuiltInRoleProvider> Providers, IReadOnlyList<string> Problems);
