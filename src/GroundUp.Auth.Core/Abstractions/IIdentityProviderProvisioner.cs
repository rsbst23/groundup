using GroundUp.Auth.Core.Dtos;
using GroundUp.Core.Results;

namespace GroundUp.Auth.Core.Abstractions;

/// <summary>
/// Creates and keeps enterprise organizations' realms (GU-69). It alone holds the provisioning credential, which may
/// create realms and administers the realms it created, so nothing else can use that credential. It only accepts
/// enterprise realm names (<see cref="EnterpriseRealmNames.IsEnterpriseRealm"/>): the shared realm and Keycloak's
/// master realm are out of its reach. Failures are results with error code <c>IDP_ERROR</c>; Keycloak's details go to
/// the log only.
/// </summary>
public interface IIdentityProviderProvisioner
{
    /// <summary>Whether the provisioning credential is configured. Without it every call fails.</summary>
    bool IsConfigured { get; }

    /// <summary>
    /// Creates the realm with GroundUp's secure defaults and the spec's settings. A realm of that name that already
    /// exists counts as created: the name is unique to its organization, so it was this request's own, retried.
    /// </summary>
    Task<OperationResult> CreateRealmAsync(EnterpriseRealmSpec spec, CancellationToken cancellationToken = default);

    /// <summary>Creates the realm's app client; an existing one with that client id counts as created (a retry).</summary>
    Task<OperationResult> CreateAppClientAsync(string realmName, AppClientSpec spec, CancellationToken cancellationToken = default);

    /// <summary>The realm's password length and session times.</summary>
    Task<OperationResult<EnterpriseRealmSettings>> GetRealmSettingsAsync(string realmName, CancellationToken cancellationToken = default);

    /// <summary>Sets the realm's password length and session times.</summary>
    Task<OperationResult> UpdateRealmSettingsAsync(string realmName, EnterpriseRealmSettings settings, CancellationToken cancellationToken = default);

    /// <summary>
    /// Opens or closes registration in the realm (GU-69 part 2: closed once the first admin has accepted). Setting the
    /// value it already has succeeds.
    /// </summary>
    Task<OperationResult> SetRegistrationAllowedAsync(string realmName, bool allowed, CancellationToken cancellationToken = default);

    /// <summary>
    /// Who may use the realm's administration console (GU-69 part 2): the users with the identity-provider rights, and,
    /// when <paramref name="includeOtherRights"/>, every other console right a realm user holds.
    /// </summary>
    Task<OperationResult<RealmConsoleAccess>> GetConsoleAccessAsync(
        string realmName, bool includeOtherRights, CancellationToken cancellationToken = default);

    /// <summary>
    /// Grants or removes, for one realm user (by <c>sub</c>), the console rights to manage the realm's identity providers
    /// and nothing else (view the realm, view and manage identity providers). Idempotent.
    /// </summary>
    Task<OperationResult> SetIdentityProviderAdminAsync(
        string realmName, string userId, bool granted, CancellationToken cancellationToken = default);

    /// <summary>Removes one console right from a realm user (one GroundUp did not grant). A right not held counts as removed.</summary>
    Task<OperationResult> RemoveConsoleRightAsync(
        string realmName, string userId, string right, CancellationToken cancellationToken = default);

    /// <summary>
    /// The realm's administration console for its own users (GU-69 part 2), where a TenantAdmin manages identity
    /// providers; null when the identity provider has no such address.
    /// </summary>
    string? ConsoleUrl(string realmName);

    /// <summary>Whether the realm exists.</summary>
    Task<OperationResult<bool>> RealmExistsAsync(string realmName, CancellationToken cancellationToken = default);

    /// <summary>Deletes the realm and everything in it. A realm that does not exist counts as deleted.</summary>
    Task<OperationResult> DeleteRealmAsync(string realmName, CancellationToken cancellationToken = default);
}
