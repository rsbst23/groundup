namespace GroundUp.Auth.Core.Dtos;

/// <summary>
/// Who may use an enterprise realm's administration console (GU-69 part 2, design §8).
/// </summary>
/// <param name="IdentityProviderAdmins">
/// The realm users (by <c>sub</c>) holding every right that lets them manage the realm's identity providers.
/// </param>
/// <param name="PartialIdentityProviderAdmins">The realm users holding some of those rights but not all.</param>
/// <param name="OtherRights">
/// Any other console right a realm user holds, with its name; read only when asked for. GroundUp grants none, so each
/// is one the organization gave itself (for example through an identity provider mapper).
/// </param>
public sealed record RealmConsoleAccess(
    IReadOnlySet<string> IdentityProviderAdmins,
    IReadOnlySet<string> PartialIdentityProviderAdmins,
    IReadOnlyList<RealmConsoleRight> OtherRights);

/// <summary>A console right a realm user holds (GU-69 part 2).</summary>
/// <param name="UserId">The user's <c>sub</c> in the realm.</param>
/// <param name="Right">The right's name in the identity provider.</param>
public sealed record RealmConsoleRight(string UserId, string Right);
