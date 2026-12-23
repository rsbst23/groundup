using System.Text.RegularExpressions;
using GroundUp.Auth.Core.Enums;

namespace GroundUp.Auth.Core.Permissions;

/// <summary>
/// The one rule for naming and describing permissions (GU-118). CLAUDE.md quotes it, the build-failing
/// tests and the startup check call it, and nothing else decides what a valid permission is.
/// <list type="bullet">
///   <item><b>Shape:</b> <c>{module}.{resource}.{operation}</c>, or <c>{module}.{operation}</c> when the
///   module has a single resource. A hyphen is allowed only inside a resource (<c>role-policies</c>).</item>
///   <item><b>Operations:</b> <see cref="StandardOperations"/> for create, read, update and delete; the
///   <see cref="ExtraVerbs"/> only for an action that is not one of them, each with its reason.</item>
///   <item><b>Access levels</b> as AWS: <c>read</c> is Read; <c>create</c>, <c>update</c>, <c>delete</c> and
///   <c>revoke</c> and <c>retry</c> are Write; <c>assign</c> and <c>delegate</c> are Permissions management; every
///   non-read operation on a <see cref="PermissionsManagementResources">resource that edits who may do what</see>
///   is Permissions management.</item>
///   <item><b>Nothing is implied:</b> no key allows another. <c>requires</c> is advice for the editor.</item>
/// </list>
/// </summary>
public static class PermissionConvention
{
    /// <summary>The longest allowed <see cref="PermissionDefinition.Name"/>.</summary>
    public const int MaxNameLength = 40;

    /// <summary>The shortest allowed <see cref="PermissionDefinition.Description"/>: room for what, where, what not.</summary>
    public const int MinDescriptionLength = 60;

    /// <summary>The operations every resource uses.</summary>
    public static readonly IReadOnlyList<string> StandardOperations = ["read", "create", "update", "delete"];

    /// <summary>
    /// Other verbs, each with the reason it is not one of the standard operations. A new verb is one
    /// line here; the convention text and the tests read this list.
    /// </summary>
    public static readonly IReadOnlyDictionary<string, string> ExtraVerbs = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["assign"] = "Gives a role to a member or takes it away. It changes no role and no member, only who holds what.",
        ["delegate"] = "Lets a management right held at a scope count in the scopes below it. It acts on no data.",
        ["revoke"] = "Withdraws an invitation or a join link while keeping its record, so it is not a delete.",
        ["retry"] = "Sends a failed event delivery again, or gives up on it (GU-125). It changes no record of the app, only whether a listener is called again.",
        ["apply"] = "Makes saved object-level grant changes count, all together (GU-40, Deferred). It creates, changes and deletes no grant."
    };

    /// <summary>
    /// Resources whose changes alter who may do what. Every operation on them except <c>read</c> is
    /// Permissions management.
    /// </summary>
    public static readonly IReadOnlySet<string> PermissionsManagementResources =
        new HashSet<string>(StringComparer.Ordinal) { "policies", "role-policies", "grants" };

    private static readonly Regex KeyShape = new(
        @"^[a-z][a-z0-9]*(\.[a-z][a-z0-9]*(-[a-z0-9]+)*)?\.[a-z]+$",
        RegexOptions.CultureInvariant | RegexOptions.Compiled);

    private static readonly string[] WriteOperations = ["create", "update", "delete", "revoke", "retry"];

    /// <summary>Whether <paramref name="key"/> has the shape of a permission key.</summary>
    /// <param name="key">The key to check.</param>
    public static bool IsValidKey(string? key) => key is not null && KeyShape.IsMatch(key);

    /// <summary>
    /// The problems of one definition, each starting with its key. Empty when it follows the convention.
    /// Checks the key, the operation, the access level, the texts and the shape of <c>requires</c>.
    /// Rules that need the other definitions (duplicates, unknown or cyclic <c>requires</c>) are in
    /// <see cref="ValidateAll"/>.
    /// </summary>
    /// <param name="definition">The definition to check.</param>
    public static IReadOnlyList<string> Validate(PermissionDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(definition);
        var problems = new List<string>();
        if (string.IsNullOrWhiteSpace(definition.Key))
        {
            return ["A permission has no key."];
        }

        var key = definition.Key;
        if (!IsValidKey(key))
        {
            problems.Add($"{key}: not a valid key. Use module.resource.operation or module.operation, lower case, with a hyphen only inside a resource.");
            return problems;
        }

        CheckOperationAndLevel(definition, problems);
        CheckTexts(definition, problems);
        CheckRequires(definition, problems);
        return problems;
    }

    /// <summary>
    /// The problems of a whole set: those of every definition, a key defined twice, a <c>requires</c>
    /// that names a key nobody defines, and cycles in <c>requires</c> (reported with their path).
    /// </summary>
    /// <param name="definitions">Every definition of every provider.</param>
    public static IReadOnlyList<string> ValidateAll(IReadOnlyList<PermissionDefinition> definitions)
    {
        ArgumentNullException.ThrowIfNull(definitions);
        var problems = new List<string>();
        foreach (var definition in definitions)
        {
            problems.AddRange(Validate(definition));
        }

        var byKey = new Dictionary<string, PermissionDefinition>(StringComparer.OrdinalIgnoreCase);
        foreach (var definition in definitions.Where(d => !string.IsNullOrWhiteSpace(d.Key)))
        {
            if (!byKey.TryAdd(definition.Key, definition))
            {
                problems.Add($"{definition.Key}: defined more than once.");
            }
        }

        foreach (var definition in byKey.Values.OrderBy(d => d.Key, StringComparer.Ordinal))
        {
            foreach (var required in (definition.Requires ?? []).Where(r => !byKey.ContainsKey(r)))
            {
                problems.Add($"{definition.Key}: requires '{required}', which no provider defines.");
            }
        }

        problems.AddRange(FindCycles(byKey));
        return problems.Distinct().ToList();
    }

    private static void CheckOperationAndLevel(PermissionDefinition definition, List<string> problems)
    {
        var key = definition.Key;
        var operation = definition.Operation;
        var level = definition.AccessLevel;
        var standard = StandardOperations.Contains(operation, StringComparer.Ordinal);
        if (!standard && !ExtraVerbs.ContainsKey(operation))
        {
            problems.Add($"{key}: '{operation}' is not an operation. Use {string.Join(", ", StandardOperations)}, or add a verb to PermissionConvention.ExtraVerbs with its reason.");
            return;
        }

        if (operation == "read")
        {
            if (level != PermissionAccessLevel.Read)
            {
                problems.Add($"{key}: a read permission has the access level Read, not {level}.");
            }

            return;
        }

        if (level == PermissionAccessLevel.Read)
        {
            problems.Add($"{key}: only a read permission has the access level Read.");
            return;
        }

        var managesPermissions = operation is "assign" or "delegate" || PermissionsManagementResources.Contains(definition.Resource);
        if (managesPermissions && level != PermissionAccessLevel.PermissionsManagement)
        {
            problems.Add($"{key}: it changes who may do what, so its access level is PermissionsManagement, not {level}.");
        }
        else if (!managesPermissions && !WriteOperations.Contains(operation, StringComparer.Ordinal))
        {
            problems.Add($"{key}: the access level of '{operation}' is not covered by the convention.");
        }
    }

    private static void CheckTexts(PermissionDefinition definition, List<string> problems)
    {
        var key = definition.Key;
        if (string.IsNullOrWhiteSpace(definition.Name))
        {
            problems.Add($"{key}: has no Name.");
        }
        else if (definition.Name.Trim().Length > MaxNameLength)
        {
            problems.Add($"{key}: the Name is {definition.Name.Trim().Length} characters; at most {MaxNameLength}.");
        }

        if (string.IsNullOrWhiteSpace(definition.Description))
        {
            problems.Add($"{key}: has no Description.");
        }
        else if (definition.Description.Trim().Length < MinDescriptionLength)
        {
            problems.Add($"{key}: the Description is {definition.Description.Trim().Length} characters; at least {MinDescriptionLength}. Say what it allows, where it shows up, what it does not include and what it is used with.");
        }

        if (string.IsNullOrWhiteSpace(definition.TranslatorNote))
        {
            problems.Add($"{key}: has no TranslatorNote.");
        }
    }

    private static void CheckRequires(PermissionDefinition definition, List<string> problems)
    {
        if (definition.Requires is null)
        {
            problems.Add($"{definition.Key}: Requires is null; use an empty list.");
            return;
        }

        foreach (var required in definition.Requires)
        {
            if (string.Equals(required, definition.Key, StringComparison.OrdinalIgnoreCase))
            {
                problems.Add($"{definition.Key}: requires itself.");
            }
            else if (!IsValidKey(required))
            {
                problems.Add($"{definition.Key}: requires '{required}', which is not a valid key.");
            }
        }

        if (definition.Requires.Distinct(StringComparer.OrdinalIgnoreCase).Count() != definition.Requires.Count)
        {
            problems.Add($"{definition.Key}: names the same required key more than once.");
        }
    }

    /// <summary>Depth-first search over <c>requires</c>; each cycle is reported once, as its path.</summary>
    private static IEnumerable<string> FindCycles(Dictionary<string, PermissionDefinition> byKey)
    {
        var state = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var path = new List<string>();
        var cycles = new List<string>();

        void Visit(string key)
        {
            state[key] = 1;
            path.Add(key);
            var requires = byKey[key].Requires ?? [];
            foreach (var next in requires.Where(r => byKey.ContainsKey(r) && !string.Equals(r, key, StringComparison.OrdinalIgnoreCase)))
            {
                if (!state.TryGetValue(next, out var seen))
                {
                    Visit(next);
                }
                else if (seen == 1)
                {
                    var start = path.FindIndex(p => string.Equals(p, next, StringComparison.OrdinalIgnoreCase));
                    cycles.Add($"{next}: requires form a cycle: {string.Join(" -> ", path.Skip(start).Append(next))}.");
                }
            }

            path.RemoveAt(path.Count - 1);
            state[key] = 2;
        }

        foreach (var key in byKey.Keys.OrderBy(k => k, StringComparer.Ordinal))
        {
            if (!state.ContainsKey(key))
            {
                Visit(key);
            }
        }

        return cycles;
    }
}
