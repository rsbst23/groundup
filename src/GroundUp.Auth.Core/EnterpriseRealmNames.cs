using System.Text.RegularExpressions;

namespace GroundUp.Auth.Core;

/// <summary>
/// The names of enterprise organizations' realms (GU-69): <c>org-</c> and the organization's id in 32 hex digits.
/// Taken from the id, never the slug: a realm's name is in every token it issues, so it cannot change, while a slug
/// can; and it does not reveal the customer.
/// </summary>
public static partial class EnterpriseRealmNames
{
    /// <summary>The prefix of every enterprise realm's name.</summary>
    public const string Prefix = "org-";

    /// <summary>The realm name of the organization <paramref name="tenantId"/>.</summary>
    public static string For(Guid tenantId) => Prefix + tenantId.ToString("N");

    /// <summary>
    /// Whether <paramref name="realmName"/> is an enterprise realm's name. The provisioner refuses any other name,
    /// so it can never change the shared realm or Keycloak's master realm.
    /// </summary>
    public static bool IsEnterpriseRealm(string? realmName) => realmName is not null && Pattern().IsMatch(realmName);

    [GeneratedRegex("^org-[0-9a-f]{32}$", RegexOptions.CultureInvariant)]
    private static partial Regex Pattern();
}
