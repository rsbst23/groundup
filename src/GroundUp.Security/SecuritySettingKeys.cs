using GroundUp.Security.Core.Configuration;

namespace GroundUp.Security;

/// <summary>The settings of a secured type (GU-40, G6): <c>security.{type}.mode</c> and <c>security.{type}.recompute</c>.</summary>
public static class SecuritySettingKeys
{
    /// <summary>The settings group.</summary>
    public const string Group = "security";

    /// <summary>The mode of <paramref name="type"/>: Off, Implied or Explicit.</summary>
    public static string Mode(SecuredType type) => $"{Group}.{Name(type)}.mode";

    /// <summary>The recompute of <paramref name="type"/>: Immediate or Deferred.</summary>
    public static string Recompute(SecuredType type) => $"{Group}.{Name(type)}.recompute";

    private static string Name(SecuredType type)
    {
        ArgumentNullException.ThrowIfNull(type);
        return type.ItemType.ToLowerInvariant();
    }
}
