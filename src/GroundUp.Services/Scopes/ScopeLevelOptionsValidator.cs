using System.Text.RegularExpressions;
using GroundUp.Core.Scopes;
using Microsoft.Extensions.Options;

namespace GroundUp.Services.Scopes;

/// <summary>
/// Checks the registered levels at startup: valid and unique keys, names present, the built-in keys not
/// registered again, every parent registered, and no cycles. A failure stops the application.
/// </summary>
public sealed partial class ScopeLevelOptionsValidator : IValidateOptions<ScopeLevelOptions>
{
    private const int MaxKeyLength = 50;
    private const int MaxNameLength = 100;

    /// <inheritdoc />
    public ValidateOptionsResult Validate(string? name, ScopeLevelOptions options)
    {
        var errors = new List<string>();
        var keys = new HashSet<string>(StringComparer.Ordinal) { ScopeLevelKeys.System };
        if (options.IncludeTenantLevel)
        {
            keys.Add(ScopeLevelKeys.Tenant);
        }

        foreach (var level in options.ApplicationLevels)
        {
            if (string.IsNullOrEmpty(level.Key) || level.Key.Length > MaxKeyLength || !KeyPattern().IsMatch(level.Key))
            {
                errors.Add($"Level key '{level.Key}' is not valid: use 1 to {MaxKeyLength} lower case letters, digits and hyphens, starting with a letter.");
            }
            else if (level.Key is ScopeLevelKeys.System or ScopeLevelKeys.Tenant)
            {
                errors.Add($"Level key '{level.Key}' is built in and cannot be registered again.");
            }
            else if (!keys.Add(level.Key))
            {
                errors.Add($"Level key '{level.Key}' is registered more than once.");
            }

            if (string.IsNullOrWhiteSpace(level.Name) || level.Name.Length > MaxNameLength)
            {
                errors.Add($"Level '{level.Key}' needs a name of 1 to {MaxNameLength} characters.");
            }
        }

        foreach (var level in options.ApplicationLevels)
        {
            if (level.ParentKey is null || !keys.Contains(level.ParentKey))
            {
                errors.Add($"Level '{level.Key}' names the parent '{level.ParentKey}', which is not registered.");
            }
        }

        // With every parent present, a level the parents-first ordering cannot place is on a cycle
        if (errors.Count == 0)
        {
            var ordered = options.GetDefinitions();
            var placed = new HashSet<string>(StringComparer.Ordinal);
            foreach (var level in ordered)
            {
                if (level.ParentKey is not null && !placed.Contains(level.ParentKey))
                {
                    errors.Add($"Level '{level.Key}' is part of a parent cycle.");
                }

                placed.Add(level.Key);
            }
        }

        return errors.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(errors);
    }

    [GeneratedRegex("^[a-z][a-z0-9-]*$")]
    private static partial Regex KeyPattern();
}
