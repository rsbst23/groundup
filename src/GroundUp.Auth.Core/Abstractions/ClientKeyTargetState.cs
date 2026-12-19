using GroundUp.Auth.Core.Enums;

namespace GroundUp.Auth.Core.Abstractions;

/// <summary>
/// What a client carries now (GU-143): the <c>kid</c>s of its published keys, or that it cannot carry any.
/// </summary>
/// <param name="Presence">Whether the realm and the client exist.</param>
/// <param name="Kids">The key ids the client carries; empty unless present.</param>
public sealed record ClientKeyTargetState(ClientKeyTargetPresence Presence, IReadOnlySet<string> Kids)
{
    /// <summary>A client that exists and carries <paramref name="kids"/>.</summary>
    public static ClientKeyTargetState Present(IEnumerable<string> kids) => new(ClientKeyTargetPresence.Present, kids.ToHashSet(StringComparer.Ordinal));

    /// <summary>A realm that exists without the client (an enterprise realm still being created).</summary>
    public static ClientKeyTargetState ClientMissing { get; } = new(ClientKeyTargetPresence.ClientMissing, new HashSet<string>());

    /// <summary>A realm that does not exist.</summary>
    public static ClientKeyTargetState RealmMissing { get; } = new(ClientKeyTargetPresence.RealmMissing, new HashSet<string>());
}
