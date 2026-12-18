# Design: Enterprise organizations, part 1: creating one (GU-69)

Requirements approved (2026-12-18). This design covers part 1 only; part 2 (sign-in on the organization's host) gets its own spec.

## 1. What exists

- `Tenant`: `TenantType` (Standard, Enterprise), `RealmName`, `IsActive`, unique `Slug`; soft-deletable and audited. `TenantScopeHierarchy` lists tenants as scopes; `FindByKeyAsync` and `HostTenantResolver` only return active tenants.
- `OrganizationProvisioningService` creates standard organizations (slug derived from the name, retried on collision, `SLUG_COLLISION` after five tries) and grants the creator the Tenant level's Admin role through `ScopeLifecycleService`.
- `IIdentityProviderAdminService` (`GroundUp.Auth.Core`), implemented by `KeycloakIdentityProviderAdminService`: realm, client and user calls, all with one token from `AdminTokenCache` (client credentials of the shared realm's admin client). That client holds `realm-management` roles of the shared realm only, so it cannot create realms. `CreateClientAsync` creates confidential clients.
- The setup wizard's `keycloak-bootstrap` step (`SetupWizardService`, `KeycloakAdminHttpClient`) signs in to the master realm with the Keycloak admin's username and password, creates the shared realm's admin client, and stores its id and secret as System settings (secret settings are AES-GCM encrypted at rest, `ISettingEncryptionProvider`).
- The shared realm's app client (`realm.json`): public, standard flow only, PKCE `S256`, direct access grants off, redirect URIs listed per host. The API builds the redirect URI from the request: `{scheme}://{host}{AuthOptions.CallbackPath}`.
- Invitations (`InvitationService`, GU-68): a pending user and a pending membership with the role granted, an `Invitation` row (`CreatedByUserId`, a hashed token), the link from `auth.invitations.accept-url` (`http://localhost:5173/invite/{token}` in dev), sent by `IInvitationEmailSender`. Acceptance re-checks that the creator may still assign the role. `FindOrCreateInviteeAsync` reuses the one user with that email.
- `SignInUserResolver` claims a pending user by verified email at sign-in. Users are found by `ExternalUserId` (unique when set).
- `AuthFlowStateCleanupSweeper`: a hosted sweep with an interval, each run a `BackgroundRun` (GU-123).

## 2. Users belong to a realm (security, needed in part 1)

Part 1 creates a pending user for the first admin. Without a realm on users, two existing paths could hand that user, and with it the enterprise organization's TenantAdmin role, to someone in the shared realm:

1. `SignInUserResolver` would claim the pending first admin when anyone signs in through the shared realm with that email.
2. `InvitationService.FindOrCreateInviteeAsync` would reuse the pending first admin for a standard organization's invitation to the same email.

So users get a realm now:

- `User.RealmName` (nullable): null for the shared realm, the realm's name for an enterprise realm. Immutable once set.
- Every user lookup by email takes the realm: `GetByEmailAsync`, `GetAllByEmailAsync` and `GetUnlinkedByEmailAsync` gain a `realmName` parameter (null = the shared realm), and all current callers pass null. A shared-realm sign-in can only claim or reuse shared-realm users, and the reverse holds in part 2.
- The `ExternalUserId` unique index stays for part 1 (Keycloak subjects are UUIDs). Part 2 moves it to (`RealmName`, `ExternalUserId`) when enterprise sign-ins arrive.
- The pending first admin is always a new user with the enterprise realm's name, never an existing one (D4: one GroundUp user per realm account).

## 2a. A person in several organizations

- **Several standard organizations:** one shared-realm account, one GroundUp user, a membership in each, the picker and two tabs as today.
- **An enterprise organization:** its people have an account in its realm, created when they register there or sign in through their company's identity provider. In GroundUp that account is its own user (D4). Jane with a personal account in "Side Project" (shared realm) and a work account at BigCo (BigCo's realm) is two users with two sign-ins: one on the shared host, one on `bigco.example.com`.
- **Two enterprise customers:** a contractor working for BigCo and Acme has an account in each realm, so two more users. Neither customer can see the other's account, which is the isolation D1 asks for.
- **Never across realms:** a user belongs to one realm and only joins organizations of that realm. A shared-realm user cannot join an enterprise organization, and an enterprise user cannot join a standard organization or another enterprise organization (the realm-scoped lookups of §2, and part 2's checks at sign-in and invitation).
- **Seeing everything in one place:** the shared host's picker lists the shared-realm account's organizations; an enterprise organization is reached on its own host. Linking a person's accounts so one picker shows all of them is a later story, and each customer would have to allow it.
- **Part 2 note:** GroundUp's auth cookie is shared across subdomains of the default domain today. An enterprise host's session must use a cookie of its own (host-only) so that signing in at `bigco.example.com` neither replaces nor reads the shared host's session. Part 2's design covers it.

## 3. Data model and migration

One `AuthDbContext` migration:

| Change | Why |
|---|---|
| `Tenant.ProvisioningStartedAt` (`timestamp`, nullable) | Set while Provisioning; null once Active. The sweep reads its age. A Provisioning tenant also has `IsActive = false`, so the host and the address never resolve to it (Requirement 6.5) with no change to those lookups. |
| `User.RealmName` (`varchar(200)`, nullable); the expression index `IX_AuthUsers_Email_Lower` on `lower("Email")` becomes one on (`RealmName`, `lower("Email")`) for the realm-scoped lookups | §2 |
| `Invitation.Kind` (`int`, default 0: `Member`; 1: `FirstAdmin`) and a filtered unique index on `TenantId` where `Kind = FirstAdmin` and the invitation is Pending or Accepted and not deleted | Requirement 7.4: one first-admin invitation per organization |

Status is derived, not stored twice: Provisioning when `ProvisioningStartedAt` is set, Active when `IsActive` (and not Provisioning), inactive otherwise.

## 4. The provisioning credential

- **Setup options:** `GroundUp:Setup:Keycloak:ProvisioningClientId` names the master-realm client (Project Tracker: `project-tracker-provisioning`), like `AdminClientId` today. Empty: the wizard skips it and enterprise creation is not configured.
- **Wizard step:** `keycloak-bootstrap` already holds a master-realm admin token. After the admin client it: finds or creates the provisioning client in the master realm (confidential, service account on, every flow off); gives its service account the master realm role `create-realm` and removes any other realm or client role it has (besides Keycloak's default `default-roles-master`, which it removes too); reads the secret; stores `auth.keycloak.provisioning-client-id` and `auth.keycloak.provisioning-client-secret` (a secret setting). Idempotent, as today. New `KeycloakAdminHttpClient` methods: realm role mappings of a service account (get, add, remove) in a given realm.
- **Options:** `KeycloakOptions.ProvisioningClientId`, `ProvisioningClientSecret`, read by `KeycloakOptionsSetup` like the admin client. `KeycloakStartupValidator` does not require them (Requirement 2.3).
- **Token:** `AdminTokenCache` takes its credential (token realm, client id, secret) from a delegate, so two instances exist: the shared realm's admin (unchanged) and the provisioning one (token from `/realms/master/...`).
- **Who uses it:** only the new provisioner (§5). When Keycloak creates a realm for a master-realm user (a service account is one), it grants that user the admin role of the new realm's `{realm}-realm` client in master, so the same token manages the realm afterwards. Verified first, in the Keycloak integration tests (risk R1).
- **Dev:** `dev-setup.ps1` already runs the wizard step; Project Tracker's `appsettings.json` names the provisioning client. A reset gives a working stack.

## 5. The provisioner (`GroundUp.Auth.Keycloak`)

A narrow interface keeps the provisioning credential away from everything else (least privilege). The generic `IIdentityProviderAdminService` stays as it is.

```csharp
// GroundUp.Auth.Core/Abstractions
public interface IIdentityProviderProvisioner
{
    bool IsConfigured { get; }
    Task<OperationResult> CreateRealmAsync(EnterpriseRealmSpec spec, CancellationToken ct = default);
    Task<OperationResult> CreateAppClientAsync(string realmName, AppClientSpec spec, CancellationToken ct = default);
    Task<OperationResult<EnterpriseRealmSettings>> GetRealmSettingsAsync(string realmName, CancellationToken ct = default);
    Task<OperationResult> UpdateRealmSettingsAsync(string realmName, EnterpriseRealmSettings settings, CancellationToken ct = default);
    Task<OperationResult> DeleteRealmAsync(string realmName, CancellationToken ct = default);   // 404 counts as done
    Task<OperationResult<bool>> RealmExistsAsync(string realmName, CancellationToken ct = default);
}

public sealed record RealmSessionSpec(int SsoSessionIdleSeconds, int SsoSessionMaxSeconds, int AccessTokenSeconds);
public sealed record EnterpriseRealmSettings(int PasswordMinLength, RealmSessionSpec Session);   // kept in step, §9a
public sealed record EnterpriseRealmSpec(string RealmName, string DisplayName, EnterpriseRealmSettings Settings, string? SmtpPassword = null);
public sealed record AppClientSpec(string ClientId, IReadOnlyList<string> RedirectUris,
    IReadOnlyList<string> PostLogoutRedirectUris, IReadOnlyList<string> WebOrigins);
```

`KeycloakIdentityProviderProvisioner` (internal) builds the full representations in one place (`EnterpriseRealmRepresentation`):

- **Realm:** `enabled`; `displayName`; `registrationAllowed: true` (closed in part 2 when the first admin accepts); `registrationEmailAsUsername: false`; `loginWithEmailAllowed: true`; `verifyEmail: true`; `resetPasswordAllowed: true`; `bruteForceProtected: true` with `failureFactor` 5, `waitIncrementSeconds` 60, `maxFailureWaitSeconds` 900, `permanentLockout: false`; `passwordPolicy` `length({min}) and notUsername and notEmail and passwordHistory(5)`; `eventsEnabled`, `adminEventsEnabled`, `adminEventsDetailsEnabled`, `eventsExpiration` 90 days; `ssoSessionIdleTimeout`, `ssoSessionMaxLifespan`, `accessTokenLifespan` from the spec; `revokeRefreshToken: true`, `refreshTokenMaxReuse: 0`; `smtpServer` copied from the shared realm (read with the shared admin token, which may read its own realm) so verification emails work; `sslRequired: external`. Keys: Keycloak's defaults (RS256 signing), which are FIPS-approved.
- **Client:** `clientId` = the shared app client's id (`KeycloakOptions.AppClientId`); `publicClient: true` (as the shared client today, D12; GU-143 changes both); `standardFlowEnabled: true`; `implicitFlowEnabled`, `directAccessGrantsEnabled`, `serviceAccountsEnabled`, OAuth device flow off; `pkce.code.challenge.method: S256`; exact `redirectUris`, `webOrigins`, `post.logout.redirect.uris` from the spec; `frontchannelLogout: true`.
- Errors: map to `IDP_ERROR` (502; 503 without a token) with the status in the log, never the response body. A 409 on create counts as success once the realm (or client) is confirmed to exist (G4). Only enterprise realm names (`EnterpriseRealmNames`, `org-` and 32 hex digits) are accepted; any other name is refused with 400 before a call, so the shared and master realms are out of reach. Keycloak refuses unknown representation fields with a bare 400 (found in task 3: the field is `ssoSessionMaxLifespan`).

## 6. Addresses

The client's redirect URIs and the first-admin link need the organization's public address, which no setting holds today (the API builds redirect URIs from the request).

- New System setting `auth.application.public-url`: the shared host's address as people type it (`https://example.com`; Project Tracker's dev seeder sets `http://localhost:5173`). Its host must equal `auth.application.default-domain`.
- `OrganizationAddress.OriginOf(publicUrl, slug)` (`GroundUp.Auth.Services`): the same scheme and port, host `{slug}.{host}` (`http://acme.localhost:5173`).
- The client: redirect `{origin}{AuthOptions.CallbackPath}`, post-logout `{origin}/`, web origin `{origin}`.
- The first-admin link: the accept URL template with its origin replaced by the organization's origin when the template's origin is the public URL's (`http://acme.localhost:5173/invite/{token}`). A template on another origin is used as it is. Part 2 reuses this for every enterprise invitation (the GU-117 comment).
- Missing or invalid `public-url`: creation returns 422 `ENTERPRISE_NOT_CONFIGURED` (as for a missing credential), before anything is written.

## 7. `EnterpriseOrganizationService` (`GroundUp.Auth.Services`)

```csharp
public interface IEnterpriseOrganizationService
{
    Task<OperationResult<EnterpriseCreationOptionsDto>> GetCreationOptionsAsync(CancellationToken ct = default);
    Task<OperationResult<EnterpriseOrganizationDto>> CreateAsync(CreateEnterpriseOrganizationDto request, CancellationToken ct = default);
}
```

No `[RequiresSystemAdmin]` attribute: who may create depends on a setting, so the service checks it (SDK-first, Requirement 3.7). `GetCreationOptionsAsync` tells the web app whether to show the form (`allowed`, and why not: `SYSTEM_ADMIN_REQUIRED`, `EMAIL_NOT_VERIFIED`, `ENTERPRISE_NOT_CONFIGURED`).

**`CreateAsync`, in order:**

1. **Who:** signed in (401); System Admin, or `auth.enterprise.creation` = `verified-users` and Keycloak reports the caller's shared-realm account's email as verified (`IIdentityProviderAdminService.FindUserByEmailAsync` on the shared realm, matched by the caller's `ExternalUserId`; a session does not store `email_verified`) (403).
2. **Configured:** the provisioner, `public-url` and the accept URL are set (422 `ENTERPRISE_NOT_CONFIGURED`, or `INVITATION_URL_NOT_CONFIGURED` for the accept URL).
3. **Validation:** `CreateEnterpriseOrganizationDtoValidator` (`GroundUp.Auth.Core`): name, slug (the slug rules and `ReservedSlugs`), email (400 with field errors).
4. **Tenant row, one transaction:**
   - Lock: `ExecuteUpdate` on the System tenant row (sets `UpdatedAt` to itself). Concurrent creations wait here until this transaction ends, so the count below is exact (Requirement 1.2) with no provider-specific locking.
   - Count enterprise tenants (any state, not deleted); at the cap, 422 `ENTERPRISE_LIMIT_REACHED`.
   - Insert the tenant: Enterprise, `IsActive = false`, `ProvisioningStartedAt = now`, `RealmName = "org-" + id` (the id's 32 hex digits; a UUID v7 starts with its timestamp, so the full id avoids collisions), `OnboardingMode = InviteOnly`. A unique-slug violation is 409 `SLUG_COLLISION` (no retry: the slug is the host).
   - Commit. The loser of two same-slug requests stops here, before any realm exists (Requirement 6.6).
5. **Realm:** `CreateRealmAsync` with the display name, `auth.enterprise.password-min-length`, and the organization's resolved session settings: SSO idle = `auth.session.token-lifetime-minutes` (GroundUp's own idle rule, "a user who makes no request for this long must sign in again"), SSO maximum = `auth.session.absolute-lifetime-minutes`, access token lifespan = the token lifetime. Kept in step afterwards by §9a.
6. **Client:** `CreateAppClientAsync` with the addresses of §6.
7. **First admin, one transaction:** a new pending user (`RealmName` = the realm, `ExternalUserId` null, email and display name the email); a pending membership; the Tenant level's Admin role granted with source `Invitation` (events deferred); the `FirstAdmin` invitation (`CreatedByUserId` = the caller).
8. **Active:** `IsActive = true`, `ProvisioningStartedAt = null`. Then the deferred role-grant events, then the email (`IInvitationEmailSender`, the link of §6) (G1).
9. 201 with `EnterpriseOrganizationDto` (id, name, slug, `Enterprise`, `Active`, the host address, `firstAdminInvitationSent`).

**Undo** (Requirement 6.2): an `UndoStack` in the service records each finished step's undo (delete the invitation, the role grant, the membership and the pending user; delete the realm, which removes its client; hard-delete the tenant so its slug is free). On a failure it runs them newest first and returns the original failure (`IDP_ERROR` 502 for the provisioner, the result as it is otherwise). An undo that fails is logged with the tenant id and realm name and left to the sweep (Requirement 6.3); the next undo still runs. Cancellation of the request does not cancel the undo (it runs with `CancellationToken.None`).

**As built (task 5):** the data steps that need SQL are in `IEnterpriseOrganizationRepository` (`GroundUp.Auth.Data.Abstractions`): the lock, the counts, `AddProvisioningAsync` (the realm name comes from the id EF generates on add), `ActivateAsync`, and `RemoveProvisioningAsync`, one undo for every row (invitations, role assignments, memberships, the realm's pending users, the tenant; hard deletes) that refuses an Active tenant. The first admin's rows are written by `FirstAdminInvitations`; link building and expiry moved from `InvitationService` to `InvitationLinks`, which both use. A System Admin can also read the latest first-admin invitation (`GetFirstAdminInvitationAsync`) for the panel of §13.

**The email** is sent after step 8 and is not undone: a send failure is logged and the organization stays (the System Admin resends, Requirement 7.5), as for other invitations.

## 8. The first-admin invitation

- `InvitationKind.FirstAdmin`. `InvitationFlowHandler` skips the creator's role check for this kind (Requirement 7.4); the token, expiry and one-use rules are unchanged. Acceptance itself is part 2; until then the enterprise refusals in `InvitationAcceptanceService` stay, so a first-admin link answers 422 `ENTERPRISE_NOT_SUPPORTED` in part 1.
- **Resend and revoke** by a System Admin: `IEnterpriseOrganizationService.ResendFirstAdminInvitationAsync(tenantId)` and `RevokeFirstAdminInvitationAsync(tenantId)`, `[RequiresSystemAdmin]`, reusing the repository's reissue and revoke. After a revoke, `CreateFirstAdminInvitationAsync(tenantId, email)` makes a new one while the organization has no active admin.
- The member invitation and join link services keep refusing enterprise organizations (Requirement 7.6).

## 9. The sweep

`EnterpriseProvisioningSweeper` (hosted, like `AuthFlowStateCleanupSweeper`): every `AuthOptions.EnterpriseProvisioningSweepInterval` (default 5 minutes) it finds tenants with `ProvisioningStartedAt` older than `EnterpriseProvisioningTimeout` (default 10 minutes, Requirement 6.4) and, for each: deletes the realm (`DeleteRealmAsync`, 404 is done), deletes the first-admin rows and the tenant (hard). Each run is a `BackgroundRun`. Several instances may sweep at once: every step is idempotent and the tenant delete is conditional on `ProvisioningStartedAt` still being set, so a creation finishing at that moment is not swept. The timeout is far above a creation's duration (a realm takes about half a second).

## 9a. Realm session times follow the settings

`auth.session.token-lifetime-minutes` and `auth.session.absolute-lifetime-minutes` can change at System or at an organization after its realm exists. `EnterpriseRealmSessionSync`, an `IEventHandler<SettingChangedEvent>` for those two keys:

- A change at an enterprise organization updates its realm (`UpdateRealmSettingsAsync` on the provisioner: SSO idle, SSO maximum, access token lifespan from the organization's newly resolved values, and the password length).
- A change at System updates every enterprise realm (each with its own resolved values, so an organization's own value still wins), in pages, as a `BackgroundRun`.
- A failed update is logged with the tenant id and realm name and retried by the sweep (§9), which also compares each Active enterprise realm's session times with the resolved settings once a day and fixes any difference. Keycloak stays in step even if an event was missed (the in-process bus does not persist events until GU-125).

GroundUp's own token lifetime and the realm's SSO idle are the same value, so the rule holds in both places: GroundUp signs a person out after that long without a request, and Keycloak's session for the realm ends after that long too, so signing in again asks for credentials.

## 10. Seeing enterprise organizations

- `ScopeNodeInfo` gains `Tags` (`IReadOnlyList<string>`, default empty): short labels a hierarchy gives a node, which scope lists show as chips. GroundUp.Core stays application-neutral; the auth module's `TenantScopeHierarchy` sets `enterprise` for enterprise tenants and `provisioning` while provisioning.
- `GetChildrenAsync` (System › Organizations) includes Provisioning tenants with their tag (only System-level readers see that list; nobody is a member of a Provisioning tenant). `FindByKeyAsync`, `HostTenantResolver` and members' lists already exclude inactive tenants.
- A self-service creator is not a member (Requirement 3.6), so the new organization is not in their list; the web app shows the result and the first admin's email.

## 11. API (`GroundUp.Auth.Api`)

`EnterpriseOrganizationsController`, thin:

| Endpoint | Service |
|---|---|
| `GET /api/organizations/enterprise/creation` | `GetCreationOptionsAsync` |
| `POST /api/organizations/enterprise` | `CreateAsync` |
| `POST /api/organizations/enterprise/{tenantId}/first-admin-invitation` (body: email) | `CreateFirstAdminInvitationAsync` |
| `POST /api/organizations/enterprise/{tenantId}/first-admin-invitation/resend` | `ResendFirstAdminInvitationAsync` |
| `GET /api/organizations/enterprise/{tenantId}/first-admin-invitation` | `GetFirstAdminInvitationAsync` |
| `POST /api/organizations/enterprise/{tenantId}/first-admin-invitation/revoke` (as the other revoke endpoints, not `DELETE`) | `RevokeFirstAdminInvitationAsync` |

New codes in `AuthErrorCodes`: `ENTERPRISE_NOT_CONFIGURED`, `ENTERPRISE_LIMIT_REACHED`. Existing: `SLUG_COLLISION`, `IDP_ERROR`, `SYSTEM_ADMIN_REQUIRED`, `EMAIL_NOT_VERIFIED`, `INVITATION_URL_NOT_CONFIGURED`. CSRF applies as to every cookie POST.

## 12. Settings

Seeded by `DefaultAuthSettingsSeeder` (System level, System Admins edit): `auth.enterprise.creation` (`system-admins` | `verified-users`), `auth.enterprise.max-organizations` (50), `auth.enterprise.password-min-length` (15), `auth.application.public-url` (empty). The realms' session times come from the existing `auth.session.*` settings (System and Tenant levels), not new ones. Project Tracker's `DevSettingsSeeder` (Development only): `public-url` `http://localhost:5173`, password length 8, and `auth.session.token-lifetime-minutes` 120 at System, the setting's maximum (2 hours without a request before signing in again, for the whole dev app; the maximum stays, because a revoked token is honored by other instances until it expires).

## 13. Project Tracker

- **System › Organizations:** a **New enterprise organization** button (when `creation.allowed`) opens a dialog: **Organization name**, **Slug** (suggested from the name as on other forms, editable, with its host shown: `acme.localhost:5173`), **First admin's email**. Field errors under the fields, other refusals in the error panel. Success: "Enterprise organization Acme created. An invitation was sent to its first admin." The list shows the `Enterprise` and `Provisioning` chips (`ScopeListPage` renders tags).
- **Session page:** the same dialog behind **Create an enterprise organization** when `creation.allowed` and the caller is not a System Admin.
- **Organization details for System Admins:** a **First admin invitation** panel (status, **Resend**, **Revoke**, and **Invite** after a revoke). If this grows the PR, it moves to part 2's web PR.
- The dev realm and `appsettings.json` name the provisioning client; the dev setup script needs no change beyond the wizard step.

## 14. Logging and telemetry

Provisioning runs under the request's correlation ID; each step logs at Information with the tenant id and realm name (`Enterprise organization {TenantId}: realm {RealmName} created`), undo steps at Warning, failed undos at Error. Never the first admin's email (`LogTemplateRulesTests`). The Keycloak calls appear as HttpClient spans under the request (GU-123).

## 15. Tests

- **Unit** (`GroundUp.Tests.Unit`): the service's checks (who, each setting value, not configured, validation, cap, slug collision), the order of the steps and each undo path with a substitute provisioner and repositories, a failing undo, the email after commit; `OrganizationAddress`; the realm and client representations (every default of Requirements 4 and 5); the sweep (old ones swept, recent ones not, a concurrent finish not swept); `InvitationFlowHandler` skipping the creator check for `FirstAdmin` only; realm-scoped email lookups.
- **Keycloak integration** (`tests/GroundUp.Tests.Integration/Auth/Keycloak`, the existing fixture, Keycloak 26.3): the wizard step creates the provisioning client with only `create-realm` and is idempotent; with that client's token a realm is created and then managed (R1); the created realm and client have the defaults (read back through the admin API); `DeleteRealmAsync` removes it and a second delete is done; a shared-realm admin token cannot create a realm.
- **API integration** (`GroundUp.Tests.Integration`, mock identity provider and a substitute provisioner): status codes and bodies for each refusal; self-service on and off; the cap; two concurrent same-slug requests (one 201, one 409, one realm created); a failure in the client step leaves no tenant, user or invitation; Provisioning tenants not resolved by host or address; **a shared-realm sign-in with the first admin's email does not claim the pending first admin, and a standard organization's invitation to that email creates a separate user** (§2).
- **Web:** vitest for the dialog (fields, slug suggestion, host preview, errors) and the tags; e2e in part 3.
- The sample's integration tests: the endpoint through Project Tracker's host (one test, the wiring).

## 16. Risks

| # | Risk | Handling |
|---|---|---|
| R1 | Keycloak does not grant a service account admin rights over a realm it creates. | **Verified (task 2, Keycloak 26.3):** it does, but the roles are in tokens issued afterwards only; the token used to create the realm gets 403 on it. The provisioner drops its cached token after creating a realm (`ProvisioningTokenCache.Invalidate`). A second wizard run keeps those roles (`org-…-realm` clients) and removes any others. |
| R2 | Realm creation is slow under load (key generation). | Measured in the integration test; the request waits about half a second, acceptable for a rare operation. |
| R3 | SMTP copied from the shared realm drifts when the shared realm's settings change. | Documented; GU-107 (realm settings from the wizard) applies them to every realm. |

## 17. Questions for Rob

| # | Question | Recommendation |
|---|---|---|
| Q1 | The enterprise realms' SSO idle timeout. FedRAMP Moderate's session lock (AC-11) is 15 minutes. | **Answered:** 15 by default, settable at System and Tenant: the existing `auth.session.token-lifetime-minutes` (default 15, a tenant value no longer than System's), applied to the realm and kept in step (§9a); 120 in dev, the setting's maximum. |
| Q2 | Users get a realm in part 1 (§2), a migration and a parameter on three repository methods, to close the claim and reuse paths before an enterprise pending user exists. | Yes, in part 1. People in several organizations: §2a. |

## 18. Gap analysis

Checked against the code after the design was approved. Each finding changes the design as stated; the sections above are read with these applied.

| # | Finding | Handling |
|---|---|---|
| G1 | **The email went out before the organization was Active** (§7 step 7 then 8). If step 8 failed, the undo deleted the invitation and the first admin had a dead link. | The email is sent after step 8, and the deferred role-grant events are published after step 8 too. A failure before that sends nothing and publishes nothing. |
| G2 | **Keycloak hides the SMTP password** when a realm is read (it returns `**********`), so copying the shared realm's SMTP settings (§5) breaks authenticated SMTP. | The provisioner copies host, port, from, display name, TLS and user from the shared realm. When `auth` is on, the password comes from a new secret System setting, `auth.enterprise.smtp-password`; when that is empty, the realm is created without the password, with a Warning in the log and an entry in TESTING.md's troubleshooting. Dev uses Mailpit without authentication. GU-107 later sets SMTP for every realm from the wizard. |
| G3 | **A slug can be 100 characters** (`CreateTenantDtoValidator`), but a host label is at most 63 (DNS). | The enterprise validator limits the slug to 63. Standard organizations also get hosts (GU-117), so their limit is noted for a follow-up rather than changed here (existing slugs would break). |
| G4 | **Retries can turn success into a conflict.** `KeycloakRetryPolicy` may retry the realm POST after Keycloak created the realm but the response was lost; the retry then gets 409. | The realm name is unique to the organization (from its id), so 409 on `CreateRealmAsync` means this request created it: the provisioner treats it as success after confirming the realm exists. The same for the client (409 then GET by client id). |
| G5 | **A failed create can still leave a realm** (Keycloak created it and then the request timed out). | The realm's undo is recorded *before* the create call and deletes only if the realm exists, so a create that failed still triggers the check. |
| G6 | **One person could fill the cap.** With self-service on, a single user could create organizations until `max-organizations` is reached, blocking everyone. | New System setting `auth.enterprise.max-per-creator` (default 1): the most enterprise organizations one non-System-Admin may have created (counted by `Tenant.CreatedBy`, any state, not deleted). 422 `ENTERPRISE_LIMIT_REACHED` names which limit. System Admins are bound only by the deployment cap. |
| G7 | **Password length changes did not reach existing realms;** §9a synced only session times. | §9a also handles `auth.enterprise.password-min-length` (a System change updates every enterprise realm's policy; Keycloak applies it at each person's next password change). The setting's range is 8 to 128 (NIST's minimum is 8). |
| G8 | **The provisioning secret is valuable:** its client administers every enterprise realm it created. | Stored encrypted, never logged or returned (Requirement 2.5); used only by the provisioner. GU-143 also moves this client to `private_key_jwt`, so no secret exists at all; noted on GU-143. Rotation: re-running the wizard step after regenerating the secret in Keycloak (documented). |
| G9 | **Hard-deleting the tenant** (undo, sweep) must remove what references it. | Only rows the creation wrote exist (the pending membership, its role grant, the invitation, the pending user); the undo deletes them in that order, then the tenant, in one transaction. A test checks no row with the tenant's id remains. |
| G10 | **The System tenant lock** (§7 step 4) must not set `UpdatedAt` to a new value on every creation (noise in the audit fields). | `ExecuteUpdate` sets `UpdatedAt = UpdatedAt` (a no-op write that still takes the row lock); `ExecuteUpdate` bypasses the audit interceptor. |
| G11 | **Who sees the tags.** `Tags` on `ScopeNodeInfo` reach every scope list, including members' own lists. | Only `enterprise` is shown to members (it is not secret to them); `provisioning` never reaches a member, since nobody is a member of a Provisioning tenant. |

## 19. Pull requests

1. **The realm and the credential:** the migration (§3), realm-scoped user lookups (§2), the provisioning credential (§4), the provisioner (§5), the Keycloak integration tests. About 15 files.
2. **Creating an enterprise organization:** settings (§12), addresses (§6), the service with undo (§7), the first-admin invitation (§8), the sweep (§9), the session sync (§9a), scope tags (§10), the API (§11), unit and API tests. About 15 files.
3. **Project Tracker:** the dialog, the Session entry, tags in lists, the first-admin panel, dev settings, TESTING.md Part 16 "Enterprise organizations" up to the invitation in the Mailbox (Sample data and Diagnostics become 17 and 18), ARCHITECTURE.md, Jira.
