using System.Text;
using System.Text.RegularExpressions;

namespace ProjectTracker.Api.Entities;

/// <summary>
/// A workspace's key (GU-117), as Jira's project keys: 2 to 10 characters, A to Z and 0 to 9, starting
/// with a letter, stored in upper case. The key names the workspace in its addresses
/// (<c>/acme/projects/WEB</c>) and, later, its issues (<c>WEB-12</c>).
/// </summary>
public static partial class WorkspaceKeys
{
    /// <summary>The longest key.</summary>
    public const int MaxLength = 10;

    /// <summary>The form of a key, after upper-casing.</summary>
    public const string Pattern = "^[A-Z][A-Z0-9]{1,9}$";

    /// <summary>The letters used when a name gives too few (for example a name of digits only).</summary>
    private const string Fallback = "PRJ";

    /// <summary>The key as stored: trimmed and upper case; null for a blank key.</summary>
    /// <param name="key">The key as typed.</param>
    public static string? Normalize(string? key)
        => string.IsNullOrWhiteSpace(key) ? null : key.Trim().ToUpperInvariant();

    /// <summary>Whether <paramref name="key"/>, normalized, has the form of a key.</summary>
    /// <param name="key">The key to check.</param>
    public static bool IsValid(string? key)
        => Normalize(key) is { } normalized && KeyRegex().IsMatch(normalized);

    /// <summary>
    /// The key a name suggests, before it is made unique: the initials of its words (<c>Web Store</c>
    /// gives <c>WS</c>), or the first four letters of a single word (<c>Marketing</c> gives <c>MARK</c>).
    /// Only A to Z and 0 to 9; it starts with a letter and has 2 to 10 characters.
    /// </summary>
    /// <param name="name">The workspace's name.</param>
    public static string Suggest(string? name)
    {
        var words = WordRegex().Matches((name ?? string.Empty).ToUpperInvariant())
            .Select(m => m.Value)
            .ToList();
        var key = words.Count > 1
            ? string.Concat(words.Select(w => w[0]))
            : words.FirstOrDefault() is { } word ? word[..Math.Min(4, word.Length)] : string.Empty;

        // It must start with a letter: drop leading digits, then make up what is missing
        key = key.TrimStart('0', '1', '2', '3', '4', '5', '6', '7', '8', '9');
        if (key.Length < 2)
        {
            var letters = new StringBuilder(key);
            foreach (var c in string.Concat(words).Where(char.IsLetter).Skip(key.Length))
            {
                if (letters.Length >= 2)
                {
                    break;
                }

                letters.Append(c);
            }

            key = letters.Length >= 2 ? letters.ToString() : Fallback;
        }

        return key.Length > MaxLength ? key[..MaxLength] : key;
    }

    /// <summary>
    /// <paramref name="baseKey"/> made unique among <paramref name="taken"/>: the base, else the base
    /// with 2, 3, … (shortened so the result stays within <see cref="MaxLength"/>).
    /// </summary>
    /// <param name="baseKey">The suggested key.</param>
    /// <param name="taken">The keys in use, upper case.</param>
    public static string FirstFree(string baseKey, IReadOnlySet<string> taken)
    {
        if (!taken.Contains(baseKey))
        {
            return baseKey;
        }

        for (var n = 2; ; n++)
        {
            var suffix = n.ToString(System.Globalization.CultureInfo.InvariantCulture);
            var candidate = baseKey[..Math.Min(baseKey.Length, MaxLength - suffix.Length)] + suffix;
            if (!taken.Contains(candidate))
            {
                return candidate;
            }
        }
    }

    [GeneratedRegex(Pattern)]
    private static partial Regex KeyRegex();

    [GeneratedRegex("[A-Z0-9]+")]
    private static partial Regex WordRegex();
}
