using System.Globalization;
using System.Text.RegularExpressions;

namespace ProjectTracker.Api.Entities;

/// <summary>Issue keys (GU-92): the project's key, a dash and the issue's number, <c>WEB-12</c>.</summary>
public static partial class IssueKeys
{
    /// <summary>The key of issue <paramref name="number"/> in the project with key <paramref name="projectKey"/>.</summary>
    public static string Format(string projectKey, int number) => $"{projectKey}-{number.ToString(CultureInfo.InvariantCulture)}";

    /// <summary>
    /// Splits <c>WEB-12</c> (any case) into the project key in upper case and the number. False for anything
    /// else, including a project key that is not a valid key and a number below 1.
    /// </summary>
    public static bool TryParse(string? key, out string projectKey, out int number)
    {
        projectKey = string.Empty;
        number = 0;
        var match = key is null ? null : KeyPattern().Match(key.Trim());
        if (match is null || !match.Success
            || !int.TryParse(match.Groups["number"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out number)
            || number < 1)
        {
            number = 0;
            return false;
        }

        projectKey = match.Groups["project"].Value.ToUpperInvariant();
        return true;
    }

    /// <summary>
    /// The number a list search means (G7): <c>WEB-12</c> or <c>12</c> is issue 12 (the prefix is not
    /// checked, the list is one project's already); null for any other text, which searches the title.
    /// </summary>
    public static int? SearchedNumber(string? term)
    {
        if (string.IsNullOrWhiteSpace(term))
            return null;
        var text = term.Trim();
        if (TryParse(text, out _, out var number))
            return number;
        return int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out number) && number >= 1 ? number : null;
    }

    [GeneratedRegex(@"^(?<project>[A-Za-z][A-Za-z0-9]{1,9})-(?<number>[0-9]{1,9})$", RegexOptions.CultureInvariant)]
    private static partial Regex KeyPattern();
}
