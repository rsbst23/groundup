namespace GroundUp.Core.Scopes;

/// <summary>
/// Well-known scope ids.
/// </summary>
public static class ScopeIds
{
    /// <summary>
    /// The one scope of the System level. System is an ordinary level with exactly one scope, so
    /// System values, roles and memberships use this id like any other scope id; no scope id is null.
    /// The value matches the former System tenant id, so it reads the same in logs.
    /// </summary>
    public static readonly Guid System = new("00000000-0000-0000-0000-000000000001");
}
