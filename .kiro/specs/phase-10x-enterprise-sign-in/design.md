# Design: Enterprise organizations, part 2: sign-in on the organization's host (GU-69)

Requirements: `requirements.md` in this folder. Part 1's design: `.kiro/specs/phase-10v-enterprise-organizations/design.md`.

## 1. What exists

| Piece | Today | Part 2 |
|---|---|---|
| `HostTenantResolutionMiddleware` | Runs first in `UseGroundUpAuth`; `IHostResolvedTenant.Tenant` names the host's organization (with `RealmName`) | Unchanged; everything below reads it |
| `AuthFlowService.InitiateFlowAsync` | Pushes the sign-in to `tenant.RealmName` on an enterprise host; System sign-in uses the shared realm on any host | Refuses System sign-in and the sign-up and join-link flows on an enterprise host (§6) |
| Code exchange, `IdTokenValidator` | Per realm (`state.Realm`) | Unchanged |
| `IIdentityProviderService.GetUserInfoAsync(accessToken)` | Shared realm only | Takes the realm (§3) |
| `LoginFlowHandler` | Returns 501 on an enterprise host after resolving the user | The enterprise branch (§5) |
| `SignInUserResolver` | `SignInRealm` is the constant null; `GetByExternalUserIdAsync` has no realm | Realm per call; can resolve without creating (§3) |
| `User.ExternalUserId` index | Unique on its own | Unique on (`RealmName`, `ExternalUserId`), nulls not distinct (§2) |
| `AuthCookieWriter` | `AuthToken` and `IdToken` with `Domain=.{default-domain}` when the domain has a dot | Host-only cookies with their own names on an enterprise host (§4) |
| `JwtAuthenticationMiddleware.ExtractToken` | Reads `AuthToken` | Reads the host's cookie (§4) |
| `AuthController.Logout` | Shared realm's logout URL | The host's realm (§3) |
| CSRF cookie | Host-only on every host | Unchanged |
| Invitations, join links | Refused for enterprise organizations (`ENTERPRISE_NOT_SUPPORTED`) | Invitations allowed (§9); join links still refused |
| Realm | `registrationAllowed = true` from creation | Closed after the first admin accepts (§7) |
| `EnterpriseProvisioningSweeper` | Every 5 minutes: stale creations; every 24 hours: realm settings | Also closes registration (5 minutes) and reconciles console rights (24 hours) (§7, §8) |
| `HostTokenReconciliationMiddleware`, `RequestScopeResolver` | A token of another organization on an enterprise host, or an enterprise token elsewhere: 401 `REAUTH_REQUIRED` | Unchanged |
| Default role | `Tenant.DefaultRoleId`, granted by `DefaultRoleAssigner` when set; nothing when not | Used by Open (§5) |
| Token refresh | `TokenRefreshMiddleware` re-issues GroundUp's token through `IAuthCookieWriter`; no Keycloak call | Writes the host's cookie through the writer (§4) |

## 2. Data model and migration

One `AuthDbContext` migration, `EnterpriseSignIn`:

| Change | Why |
|---|---|
| `IX_AuthUsers_ExternalUserId` (unique) replaced by `IX_AuthUsers_RealmName_ExternalUserId`, unique, `NULLS NOT DISTINCT` (Npgsql `AreNullsDistinct(false)`, Postgres 15+) | Requirement 1.1: a `sub` is unique per realm. Without `NULLS NOT DISTINCT`, two shared-realm users (realm null) could share a `sub`. Rows with a null `ExternalUserId` (pending users) are not constrained: `NULLS NOT DISTINCT` would make two pending users of one realm collide, so the index has the filter `"ExternalUserId" IS NOT NULL`. |
| `Tenant.JoinPolicy` (`int`, not null, default 0 = `Open`) | Requirement 4.1. Enum `JoinPolicy { Open = 0, PreRegisteredOnly = 1 }` in `GroundUp.Auth.Core.Enums`. |
| `Tenant.IdentityProviderAlias` (`varchar(100)`, nullable) | Requirement 7.2: the company's provider, as named in Keycloak. Validated as Keycloak aliases are: letters, digits, `-`, `_`, `.`. |
| `Tenant.RegistrationClosedAt` (`timestamp`, nullable) | Requirement 5.2: null until the realm's registration is known to be closed. The sweep reads it. |

Existing rows: every user keeps its `sub`; no two current users share one (they are all shared-realm and the old index was unique). The migration needs no data step.

## 3. Identity per realm (Requirement 1)

**Repository.** `IUserRepository.GetByExternalUserIdAsync(string externalUserId, string? realmName, CancellationToken)`: the realm becomes a parameter, like the email lookups of part 1. `LinkIdentityAsync` keeps its signature; the pending user it links already has its realm.

**`SignInUserResolver`.** `ResolveAsync(ExternalUserInfo userInfo, string? realmName, Guid? invitedPendingUserId = null, CancellationToken)`, and `FindAsync` with the same parameters:

- The constant `SignInRealm` goes; every step uses `realmName`: the known-identity lookup, the invited pending user's realm check, the verified-email claim (`GetUnlinkedByEmailAsync(email, realmName)`), and the new user (`RealmName = realmName`).
- `FindAsync` runs the same steps but returns null instead of creating a user; `ResolveAsync` is `FindAsync`, then create. The enterprise sign-in uses `FindAsync`, so a refused person leaves no row (Requirement 4.3).
- Callers pass `state.Realm` (null for the shared realm): the realm the flow went through, saved with the flow state, so a callback can never resolve users of another realm.

**Userinfo.** `IIdentityProviderService.GetUserInfoAsync(string accessToken, string? realm = null)`. `KeycloakIdentityProviderService` uses `realm ?? SharedRealmName` in the URL, as `ExchangeCodeForTokensAsync` already does. Every flow handler passes `state.Realm`. The bearer-token fallback in `JwtAuthenticationMiddleware` passes nothing (D11).

**Email lookups.** `InvitationService.FindOrCreateInviteeAsync` and `MemberManagementService` (line 265) pass `tenant.RealmName`. The pending user an invitation creates gets the tenant's realm.

**Sign-out.** `AuthController.Logout` uses `IHostResolvedTenant.Tenant?.RealmName ?? SharedRealmName` for the logout URL, and reads the host's ID token cookie (§4). The post-logout address is the request's host, which part 1 registered on the realm's client.

## 4. Cookies per host (Requirement 2)

A small internal type in `GroundUp.Auth.Services`:

```csharp
internal readonly record struct AuthCookieNames(string Token, string IdToken, bool HostOnly);

internal static class AuthCookieNaming
{
    // Enterprise host: host-only, names of its own; __Host- prefix when Secure (browsers then refuse a Domain on it)
    public static AuthCookieNames For(TenantDto? hostTenant, AuthOptions options);
}
```

- Shared host (no host tenant, or a standard organization's subdomain): `options.CookieName`, `options.IdTokenCookieName`, domain from `auth.application.default-domain` as today.
- Enterprise host: `options.EnterpriseCookieName` (default `OrgAuthToken`) and `options.EnterpriseIdTokenCookieName` (default `OrgIdToken`), no `Domain`. When `options.CookieSecure` is true the names get the `__Host-` prefix, so a browser accepts them only host-only, `Path=/` and Secure, and no other subdomain can plant one (cookie tossing). In development (`CookieSecure = false`, plain http) the names have no prefix.
- `AuthCookieWriter` takes `IHostResolvedTenant` and uses `For(...)` for every write and clear. `TokenRefreshMiddleware` and every flow write through it, so refresh on an enterprise host writes the enterprise cookie (Requirement 2.4).
- `JwtAuthenticationMiddleware.ExtractToken` reads only `For(...).Token`. On an enterprise host the shared `AuthToken`, which the browser sends because of its parent-domain `Domain`, is never read (Requirement 2.2). A bearer header is read as today, and `HostTokenReconciliationMiddleware` refuses a token of another organization (Requirement 2.5).
- `AuthCookieStartupValidator` checks that the enterprise names differ from the shared ones.

Development uses `localhost`, a single-label domain, so every cookie is host-only already. The two cookies side by side are tested with a configured multi-label domain (§13).

## 5. Signing in on the enterprise host (Requirements 3 and 4)

`LoginFlowHandler`, after the ID token and userinfo, replaces the 501 branch with `EnterpriseSignIn.HandleAsync(userInfo, hostTenant, idToken, authTime)`, a new internal class in `GroundUp.Auth.Services/Enterprise`:

1. **Find** the user with `FindAsync(userInfo, hostTenant.RealmName)`. The verified-email claim inside the resolver links a pending user of that realm (an invitation's).
2. **Membership** of the user in the organization:
   - **Active:** sign in.
   - **Pending** (an invitation is waiting) and a pending invitation for this user in this organization: accept it (§9.4), then sign in. Under either policy.
   - **Inactive** (removed): refuse, 403 `ACCESS_REMOVED`. Never re-added under Open (Requirement 3.4).
   - **None:**
     - `PreRegisteredOnly`: refuse, 403 `INVITATION_REQUIRED`. No user is created.
     - `Open`: create the user if step 1 found none (`ResolveAsync`), add an Active membership, and grant the default role through `DefaultRoleAssigner` (nothing when none is set). Then sign in.
3. **Sign in:** `TokenService.GenerateTokenAsync(userId, tenantId, [auth_time])` as the host-pinned sign-in does today, the tenant's session guard, `AuthCookieWriter` (enterprise names), the ID token cookie. No picker.

**Two first sign-ins at once (Requirement 4.2).** The membership's unique index (user, level, scope) decides: the second `AddForTenantAsync` gets 409, and the handler re-reads the membership and signs in. The user row is protected by the new identity index: the second insert gets 409 and the resolver re-reads by identity.

**Refusals.** `FlowResult.Error(code, message, 403)`; the callback page shows the message and a **Sign out** button that calls `/auth/logout`, which ends the realm session (Requirement 3.5). Without it, the next sign-in would silently reuse the realm session and fail again.

**Open without a default role.** The person joins with no role, which is what a standard organization's join link does today. Project Tracker's implicit access per scope still applies.

## 6. Flows on an enterprise host (Requirement 3.6, 3.9)

`AuthFlowService.InitiateFlowAsync` refuses with 404 `NOT_FOUND` when the host tenant is enterprise and the flow is `SystemLogin`, `NewOrganization`, `SimpleSignup` or `JoinLink`. Only `Login` and `Invitation` start there. The 404 does not say why, like an unknown route; the web's System sign-in link is shown only on the shared host.

## 7. The first admin (Requirement 5)

**Acceptance.** `InvitationAcceptanceService` drops its enterprise refusal for the first admin (other enterprise invitations follow in PR 4), and refuses an enterprise invitation anywhere but its organization's host (403 `INVITATION_WRONG_ORGANIZATION`). `InvitationFlowHandler` refuses a sign-in that did not go through the host's realm (400 `WRONG_REALM`). `ChoosePageAsync` keeps its account look-up only for a `FirstAdmin` invitation while `RegistrationClosedAt` is null; every other enterprise invitation gets the sign-in page (registration is closed, Requirement 6.4). `InvitationFlowHandler` resolves the user in `state.Realm` and accepts as today.

**Closing registration.** After the acceptance commits, `InvitationFlowHandler` publishes `InvitationAccepted` with the invitation's `Kind`; `FirstAdminAcceptedHandler` calls `EnterpriseRealmMaintenance.CloseRegistrationAsync(tenant)` for a `FirstAdmin` one:

1. `IIdentityProviderProvisioner.SetRegistrationAllowedAsync(realm, false)` (new; a partial realm update of `registrationAllowed`).
2. On success, `Tenant.RegistrationClosedAt = now`.
3. A failure is logged with the organization's id and realm; the acceptance still succeeds.

The sweeper's 5-minute run calls `CloseRegistrationAsync` for every enterprise organization with `RegistrationClosedAt` null and an accepted first-admin invitation (`IEnterpriseOrganizationRepository.ListRegistrationToCloseAsync`). Setting `registrationAllowed = false` twice is harmless, so instances may race. The 24-hour realm check also sets it false on every organization with `RegistrationClosedAt` set, which repairs a realm changed by hand.

**409.** A new first-admin invitation after acceptance already returns 409: part 1's filtered unique index allows one Pending or Accepted first-admin invitation per organization. The accepted link returns 410 `INVITATION_ALREADY_USED` like every used invitation. Neither reads Keycloak (Requirement 5.3).

**Same person through the company's provider (Requirement 5.5).** Keycloak's default first broker login flow, which part 1 does not change, detects the existing account with the same email and asks the person to confirm by signing in with their password ("Link account"). The provider account is then linked to the same Keycloak user, so the same `sub`, the same GroundUp user and the same membership. A Keycloak integration test checks that a new realm's `firstBrokerLoginFlowAlias` is `first broker login` and that the flow contains `idp-confirm-link` (§13).

## 8. Console rights for TenantAdmins (Requirement 5.4, Q1)

**What they get:** in their realm's `realm-management` client, the roles `view-realm`, `view-identity-providers` and `manage-identity-providers`. With them, the person opens `{keycloak}/admin/{realm}/console/`, sees the realm read-only, and adds, changes and removes identity providers and their mappers. They cannot change clients, keys, authentication flows, users or realm settings. `view-realm` is needed for the identity provider page's flow drop-downs; the Keycloak integration test confirms the exact set (R1).

**Who:** the realm users who hold the built-in Tenant Admin role (`IsBuiltIn`, assignable at Tenant) in the organization with an Active membership. Never System Admins (shared realm).

**How it stays in step:** one idempotent method, `EnterpriseConsoleRights.ReconcileAsync(tenant)`:

1. Wanted: the `ExternalUserId`s of the organization's TenantAdmins (users of the realm, Active, with an identity).
2. Current: the users holding each of the three roles in the realm (`GET /admin/realms/{realm}/clients/{realm-management}/roles/{role}/users`).
3. Grant the missing, remove the extra (`role-mappings/clients/{id}`).

It runs:

- after a first-admin acceptance (with the registration close, §7);
- on `EntityCreatedEvent<UserRoleDto>` and `EntityDeletedEvent<UserRoleDto>` for a built-in Tenant Admin role in an enterprise organization. A member's removal publishes the deleted event for each removed assignment (`ScopeAccessRevoker`), so removals are covered. A handler failure is logged; the event's publisher is unaffected;
- in the sweeper's 24-hour realm check, for every enterprise organization, which repairs a missed event or a failed call.

`IIdentityProviderProvisioner` gains `GetClientRoleHoldersAsync(realm, clientId, role)` and `SetClientRoleAsync(realm, userId, clientId, role, granted)`. The provisioning client administers the realms it created, so it may do this.

**Other realm-management roles.** A TenantAdmin could add a provider mapper that grants a role to people signing in through it, including `realm-admin` of their own realm. The effect stays inside their organization: their realm's tokens reach only their organization (`RequestScopeResolver`). The 24-hour check lists the holders of every other `realm-management` role in the realm, logs a Warning with the organization's id and the role name, and removes them. Keycloak lets the provisioning client unmap only roles it could hold itself, so `realm-admin` (which includes impersonation) cannot be removed: the daily warning reports it (confirmed against Keycloak 26.3). A mapper would grant the role again at the person's next sign-in, so the warning is what matters; restricting mappers is Keycloak fine-grained admin permissions, a later story (R2).

## 9. Invitations for enterprise organizations (Requirement 6)

1. **Creation.** `InvitationService.GetCurrentStandardTenantAsync` becomes `GetCurrentTenantAsync`, with no enterprise refusal. `FindOrCreateInviteeAsync` looks up and creates users in `tenant.RealmName`. The accept link is `OrganizationAddress.AcceptUrlOf(template, publicUrl, slug)` for an enterprise organization, the helper part 1 uses for the first admin.
2. **Several at once.** `POST /api/invitations/bulk` with `{ emails: string[], roleId, expiresAt? }`, at most 50 emails (400 above). `IInvitationService.CreateManyAsync` validates each email, drops duplicates (case-insensitive), and calls the existing single creation for each in its own transaction, returning one result per email: `Created` (with the invitation), `AlreadyMember`, `AlreadyInvited`, `Invalid`. 200 even when some fail; the permission is `auth.invitations.create`, as for one. Works for standard organizations too.
3. **The wrong host.** `POST /auth/invitations/lookup` returns `organizationOrigin` (the organization's origin) for an enterprise invitation. The web's invite page compares it with `window.location.origin` and, when they differ, replaces the location with `{organizationOrigin}/invite/{token}` before anything else. `accept` on a host that is not the organization's returns 403 `INVITATION_WRONG_ORGANIZATION` as today, which now also covers the shared host for an enterprise invitation.
4. **Accepting at sign-in (Requirement 4.4, 6.4).** `EnterpriseSignIn` (§5) finds a Pending membership and the user's pending invitation in the organization (`IInvitationRepository.GetPendingForUserAsync(userId, tenantId)`; the pending user was claimed by verified email in step 1). It accepts it through the code the invitation flow uses, extracted from `InvitationFlowHandler` into `InvitationAcceptor.AcceptAsync(invitation, user, ct)` (`GetPendingForUserAsync` is new): `TryAcceptAsync`, activate the membership, publish `InvitationAccepted`. The creator check (step 7 of the flow handler) runs as in the flow.
5. **Join links** stay refused. `JoinLinkService` and `JoinLinkAcceptanceService` keep `ENTERPRISE_NOT_SUPPORTED`, with the message "Join links are not available for enterprise organizations."

## 10. Sign-in settings of an organization (Requirements 4.6, 7)

`GET /api/organizations/sign-in` and `PUT /api/organizations/sign-in` for the current organization (`ITenantContext`), body `OrganizationSignInDto(JoinPolicy JoinPolicy, string? IdentityProviderAlias)`:

- `IOrganizationSignInService` in `GroundUp.Auth.Services`, with `[RequiresPermission]` on the interface: `auth.sign-in.read` and `auth.sign-in.update`, new keys in `PermissionKeysAuth`, Tenant level. The built-in Tenant Admin has every key. System Admins get it as they get other organization-level keys (the permission evaluator's System rule; confirmed in the task).
- Enterprise organizations only: a standard organization gets 422 `ENTERPRISE_ONLY` (`IdentityProviderAlias` and the policy have no effect there).
- `IdentityProviderAlias` is checked for its format only. GroundUp does not ask Keycloak whether the provider exists: Keycloak shows its sign-in page when the hint names no provider, so a wrong alias degrades to the password page, never to a dead end.
- The response also carries `consoleUrl` (`KeycloakAdminLinkBuilder`, `{public}/admin/{realm}/console/`).

**The hint.** `AuthFlowService` adds `IdpHint = hostTenant.IdentityProviderAlias` to `AuthUrlRequest` for the `Login` and `Invitation` flows, unless the request asks for the password sign-in (`FlowInitiationRequest.PasswordSignIn`, from `GET /auth/login?passwordSignIn=true`). `AuthUrlBuilderService` puts `kc_idp_hint` in the pushed request (PAR) and in the authorization URL: Keycloak 26.3 ignores a pushed `kc_idp_hint`, as it does a pushed `prompt=create`, and the hint only chooses where the realm sends the browser (confirmed by the Keycloak integration test, R3; an unknown alias shows the realm's sign-in page). The first admin's registration gets no hint, since they register a password account first.

## 11. Project Tracker

1. **Organization › Sign-in** (gear menu, enterprise organizations, `auth.sign-in.read`): Who can join (Open, Pre-registered only), Company sign-in (the alias, with a note on where to find it in Keycloak), and **Open the Keycloak console** (`consoleUrl`).
2. **Members › Invite:** a text area for several emails (one per line or comma-separated) and one role; after sending, a table of each email's result. Uses the bulk endpoint for one email too.
3. **Callback refusals:** the existing callback error page shows `ACCESS_REMOVED` and `INVITATION_REQUIRED` in plain words ("Your access to {organization} was removed. Ask an administrator of {organization} if you need it back." / "{organization} lets in invited people only. Ask an administrator to invite you.") with **Sign out**.
4. **Sign-in page on an enterprise host:** when the organization has a provider alias, a small **Sign in with a password account** link under the main button (`passwordSignIn=true`). The System sign-in link is hidden on enterprise hosts.
5. **System › Organizations › First admin panel:** once accepted, "Registration closed" (from `RegistrationClosedAt`) and the next step, "Connect the company's identity provider", with the console link.
6. **Invite page:** the redirect to the organization's host (§9.3).

## 12. Logs

- `EnterpriseSignIn`: "Enterprise sign-in: user {UserId} joined tenant {TenantId} ({JoinPolicy})", "… refused ({Code}) in tenant {TenantId}" with the user id when one exists. Never the email.
- `CloseRegistrationAsync` and `ReconcileAsync`: tenant id, realm name, result, and counts (granted, removed). Warning for a foreign `realm-management` role holder (the role name, not the user's name).
- Covered by `LogTemplateRulesTests` (no `{Email}` placeholders).

## 13. Tests

**Unit (`GroundUp.Tests.Unit`, NSubstitute):**
- `SignInUserResolver` per realm: a `sub` known in another realm is not found; `FindAsync` creates nothing; the verified-email claim stays in the realm.
- `EnterpriseSignIn`: Active; Pending with an invitation (both policies); Inactive; none under each policy; Open with and without a default role; the 409 re-read.
- `AuthCookieNaming`: shared, standard subdomain, enterprise, Secure prefix.
- `AuthFlowService`: the refused flows on an enterprise host; the hint and `passwordSignIn`.
- `EnterpriseConsoleRights.ReconcileAsync`: grants and removals computed from substitutes; foreign role holders removed and warned.
- `InvitationService.CreateManyAsync`: duplicates, limits, mixed results.

**Keycloak integration (Testcontainers, Keycloak 26.3, `GroundUp.Tests.Integration`):**
- `SetRegistrationAllowedAsync` closes registration (the realm reads back false; the registration page answers "Registration not allowed").
- Console rights: a user given the three roles gets an admin token for their realm (direct grant through `admin-cli` in that realm), can list and create an identity provider, and is refused (403) when changing the app client, the realm's settings and users; holders read back.
- Userinfo in an enterprise realm with that realm's access token; the logout URL ends that realm's session.
- `kc_idp_hint` in a pushed request redirects to the provider (a second realm brokered as an OpenID Connect provider, the shape part 3's `corp-idp` takes).
- A new realm's first broker login flow is the default one with `idp-confirm-link`.

**API integration (mock identity provider, `GroundUp.Auth.Tests.Common` factory):**
- Sign-in on an enterprise host: each case of §5, for both policies; no user row after a refusal; two concurrent first sign-ins make one membership.
- Cookies with `auth.application.default-domain = example.test`: sign in on `app.example.test` and on `acme.example.test` in one cookie container; each host's session survives the other's sign-in and sign-out; the enterprise cookie has no `Domain`; the shared cookie sent to the enterprise host is ignored.
- Refresh on the enterprise host writes the enterprise cookie.
- System, new-organization, sign-up and join-link flows on an enterprise host: 404.
- Invitations: creation for an enterprise organization makes a realm user; a shared-realm user with the same email is not reused; bulk results; lookup's `organizationOrigin`; accept on the shared host 403; the 409 and 410 of §7.
- Sign-in settings API: permissions, standard organization 422, alias format.
- Identity index: the same `sub` in two realms makes two users; in one realm, one.
- All 7 auth flows' existing tests stay green.

**Project Tracker e2e:** `enterprise.spec.ts` gains the first admin's acceptance on `{slug}.localhost:5173` (registration in the realm, then the organization's home), then checks that the realm's registration page is refused; and a second person signing in under Pre-registered only gets the refusal page.

## 14. Risks

| # | Risk | Handling |
|---|---|---|
| R1 | The console needs more roles than the three for the identity provider pages (Keycloak versions differ) | Confirmed against Keycloak 26.3: with the three, a user lists and creates providers and is refused on clients, users, realm settings and keys (`view-realm` shows the public key list); the set is one constant |
| R2 | A TenantAdmin grants their own users other `realm-management` roles through a provider mapper | Confined to their organization; the 24-hour check warns and removes what Keycloak lets it (not `realm-admin`); fine-grained admin permissions later |
| R3 | `kc_idp_hint` not honoured in a pushed request, or an unknown alias not falling back to the sign-in page | Integration tests for both; fallback is sending the hint as a plain query parameter beside `request_uri` |
| R4 | Browsers and `__Host-` cookies on `*.localhost` | Development uses no prefix (`CookieSecure = false`); the prefix is only with Secure, which needs https |
| R5 | A company's provider sends an unverified email, so invitations do not match at sign-in | The admin guide (part 3) says to turn on Trust email; the invitation link still works, since it proves the person |
| R6 | Two instances reconcile console rights at once | Grants and removals are idempotent in Keycloak (adding a held role and removing a missing one succeed) |

## 15. Gap analysis

| # | Gap | Resolution |
|---|---|---|
| G1 | Jira's "a second acceptance returns 409": the same link returns 410 today, like every used invitation | §7: 409 for a new first-admin invitation (the existing index), 410 for the used link; Jira's criterion reworded |
| G2 | GroundUp has no built-in Member role, so "Open joins with the default role (Member)" has no role to set | Open grants the default role when one is set, as join links do; no role is created (requirements D2, 4.2) |
| G3 | The resolver creates a user before the join policy is known | `FindAsync` (§3, §5) |
| G4 | A refused person's realm session makes the next sign-in fail silently again | The refusal page's Sign out ends the realm session (§5) |
| G5 | Sign-up, new-organization and join-link flows were never considered on an enterprise host | Refused with 404 (§6) |
| G6 | Console rights could be left behind when a TenantAdmin is removed and the event handler fails | The 24-hour reconcile (§8) |
| G7 | A removed member with a new invitation: Inactive would refuse them | `EnsurePendingMembershipAsync` already turns Inactive into Pending on invitation, so §5 sees Pending and accepts |
| G8 | Open plus a pending invitation for an email the provider did not verify | The pending user is not claimed, so the person joins under Open with the default role and the invitation stays pending; its link still works (R5) |
| G9 | Cookie tossing: a sibling subdomain setting a parent-domain `OrgAuthToken` | `__Host-` prefix when Secure (§4); all subdomains are GroundUp's own anyway |
| G10 | The first admin's acceptance with a provider alias already set | No hint while registration is open (§10) |

## 16. Pull requests

1. **Identity and cookies per realm:** migration, repository and resolver per realm, userinfo and sign-out per realm, cookies per host, the flows refused on an enterprise host, sign-in of existing members (the 501 removed). Tests for those.
2. **The first admin:** acceptance on the host, closing registration with the sweep, console rights with the reconcile and the event handler; Keycloak integration tests; the First admin panel; e2e for the acceptance.
3. **Join policy and company sign-in:** `EnterpriseSignIn`'s policy branch, the sign-in settings API, the hint and the password sign-in link, the refusal pages, Organization › Sign-in.
4. **Enterprise invitations:** creation per realm, bulk, the wrong-host redirect, acceptance at sign-in, Members › Invite.

Jira listed three PRs for part 2; the first admin's pieces (registration and console rights) are enough for a PR of their own. Each stays near 15 files.
