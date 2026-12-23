using System.Collections.Concurrent;

namespace GroundUp.Security.Performance;

/// <summary>
/// The pair key of design E2: a name-based UUID (version 5) of a scope id and a role id, so one indexed column
/// matches "this role, held at this scope".
/// </summary>
public static class PairKeys
{
    private static readonly Guid Namespace = new("6b1f3c9e-0b7a-4d38-9f2e-5a1d2c3b4e5f");
    private static readonly ConcurrentDictionary<(Guid, Guid), Guid> Cache = new();

    public static Guid Of(Guid scopeId, Guid roleId) =>
        Cache.GetOrAdd((scopeId, roleId), k => UUIDNext.Uuid.NewNameBased(Namespace, $"{k.Item1:N}{k.Item2:N}"));
}
