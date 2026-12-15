using GroundUp.Auth.Core;
using GroundUp.Auth.Services.Configuration;
using Microsoft.Extensions.Options;

namespace GroundUp.Auth.Services;

/// <summary>
/// The slugs no organization may have (GU-117): the framework's (<see cref="AuthReservedSlugs.BuiltIn"/>)
/// and the application's (<see cref="AuthOptions.ReservedSlugs"/>), compared in lower case.
/// </summary>
public sealed class ReservedSlugs
{
    private readonly HashSet<string> _all;

    /// <summary>Initializes a new instance from the auth options.</summary>
    /// <param name="options">The auth options; their <see cref="AuthOptions.ReservedSlugs"/> are added.</param>
    public ReservedSlugs(IOptions<AuthOptions> options)
        : this(options.Value.ReservedSlugs)
    {
    }

    /// <summary>Initializes a new instance with the application's own reserved slugs.</summary>
    /// <param name="applicationSlugs">The application's reserved slugs, in any case.</param>
    public ReservedSlugs(IEnumerable<string>? applicationSlugs)
    {
        _all = AuthReservedSlugs.BuiltIn
            .Concat(applicationSlugs ?? [])
            .Where(s => !string.IsNullOrWhiteSpace(s))
            .Select(s => s.Trim().ToLowerInvariant())
            .ToHashSet(StringComparer.Ordinal);
    }

    /// <summary>Every reserved slug, in lower case.</summary>
    public IReadOnlyCollection<string> All => _all;

    /// <summary>Whether <paramref name="slug"/> is reserved, ignoring case.</summary>
    /// <param name="slug">The slug to check.</param>
    public bool IsReserved(string slug)
        => !string.IsNullOrWhiteSpace(slug) && _all.Contains(slug.Trim().ToLowerInvariant());
}
