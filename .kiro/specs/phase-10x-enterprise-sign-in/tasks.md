# Tasks: Enterprise organizations, part 2: sign-in on the organization's host (GU-69)

Requirements and design approved (2026-12-20), with the gap analysis (design §15) applied. One numbered task at a time, then stop for Rob's review.

## PR 1: identity and cookies per realm

- [x] 1. Users per realm
  - [x] 1.1 Migration `EnterpriseSignIn` (`AuthDbContext`): the (`RealmName`, `ExternalUserId`) unique index, nulls not distinct, filtered on `ExternalUserId IS NOT NULL`; `Tenant.JoinPolicy` (default Open), `Tenant.IdentityProviderAlias`, `Tenant.RegistrationClosedAt`; the `JoinPolicy` enum; `TenantDto` carries the three (design §2)
  - [x] 1.2 `GetByExternalUserIdAsync` takes the realm; `SignInUserResolver` takes the realm per call, and `FindAsync` resolves without creating; every caller passes `state.Realm` or null (design §3)
  - [x] 1.3 `GetUserInfoAsync(accessToken, realm)`; the flow handlers pass `state.Realm`; the bearer fallback passes nothing (D11)
  - [x] 1.4 Unit tests (resolver per realm, `FindAsync`, userinfo per realm); integration: the same `sub` in two realms makes two users, in one realm one
- [ ] 2. Cookies, sign-out and flows on the host
  - [ ] 2.1 `AuthCookieNaming`; `AuthOptions.EnterpriseCookieName` and `EnterpriseIdTokenCookieName`; `AuthCookieWriter` and `JwtAuthenticationMiddleware` use them; the startup validator checks the names differ (design §4)
  - [ ] 2.2 `AuthController.Logout`: the host's realm and the host's ID token cookie (design §3)
  - [ ] 2.3 `AuthFlowService`: System sign-in, new organization, sign-up and join link return 404 on an enterprise host (design §6)
  - [ ] 2.4 `LoginFlowHandler`: the 501 branch becomes `EnterpriseSignIn` for Active members only (the policy branch is task 6); refusals for no membership use `INVITATION_REQUIRED` until then
  - [ ] 2.5 Unit tests (naming, refused flows); API integration on `example.test`: the two sessions kept apart, sign-out of one keeps the other, refresh writes the enterprise cookie, the refused flows, an Active member signs in on the host
  - [ ] 2.6 All suites green
  - **Stop: Rob reviews PR 1. Open the PR.**

## PR 2: the first admin

- [ ] 3. Accepting and closing registration
  - [ ] 3.1 `InvitationAcceptanceService` and `InvitationFlowHandler` accept a first-admin invitation on the host (realm user; the page choice of design §7)
  - [ ] 3.2 `IIdentityProviderProvisioner.SetRegistrationAllowedAsync`; `EnterpriseRealmMaintenance.CloseRegistrationAsync` after acceptance; the sweeper's 5-minute close and the 24-hour check (design §7)
  - [ ] 3.3 Unit tests (acceptance, close on failure and retry); Keycloak integration: registration closed; a new realm's first broker login has `idp-confirm-link`
- [ ] 4. Console rights
  - [ ] 4.1 Provisioner: `GetClientRoleHoldersAsync`, `SetClientRoleAsync`; `EnterpriseConsoleRights.ReconcileAsync`, including other `realm-management` holders warned and removed (design §8)
  - [ ] 4.2 Runs after acceptance, on `UserRoleDto` created and deleted events for the built-in Tenant Admin in an enterprise organization, and in the 24-hour check
  - [ ] 4.3 Unit tests (reconcile); Keycloak integration: with the three roles a user can list and create an identity provider and is refused on the app client, realm settings and users (R1)
- [ ] 5. Pages and e2e
  - [ ] 5.1 System › Organizations › First admin panel: "Registration closed" and the console link (design §11.5)
  - [ ] 5.2 Vitest; e2e: the first admin accepts on `{slug}.localhost:5173`, then the realm refuses registration
  - [ ] 5.3 All suites and e2e green
  - **Stop: Rob reviews PR 2. Open the PR.**

## PR 3: join policy and company sign-in

- [ ] 6. The join policy at sign-in
  - [ ] 6.1 `EnterpriseSignIn`: Pending with an invitation, Inactive (`ACCESS_REMOVED`), none under each policy, Open with the default role, the concurrent 409 re-read (design §5); `InvitationAcceptor` extracted from `InvitationFlowHandler` (design §9.4)
  - [ ] 6.2 Unit tests for each case; API integration: both policies, no user row after a refusal, two concurrent first sign-ins make one membership
- [ ] 7. Sign-in settings and the hint
  - [ ] 7.1 `auth.sign-in.read` and `auth.sign-in.update`; `IOrganizationSignInService`; `GET` and `PUT /api/organizations/sign-in` with `consoleUrl` (design §10)
  - [ ] 7.2 `AuthUrlRequest.IdpHint` and `kc_idp_hint` in the pushed request; `passwordSignIn=true` leaves it out; no hint while registration is open
  - [ ] 7.3 Unit and API integration tests (permissions, standard organization 422, alias format); Keycloak integration: the hint goes to a brokered realm, an unknown alias shows the sign-in page (R3)
- [ ] 8. Pages
  - [ ] 8.1 Organization › Sign-in; the refusal messages with Sign out; the password sign-in link on an enterprise host; the System sign-in link hidden there (design §11)
  - [ ] 8.2 Vitest; e2e: Pre-registered only refuses a person not invited
  - [ ] 8.3 All suites and e2e green
  - **Stop: Rob reviews PR 3. Open the PR.**

## PR 4: enterprise invitations

- [ ] 9. Invitations per realm
  - [ ] 9.1 `InvitationService`: no enterprise refusal, invitees in the organization's realm, the link on its host; `MemberManagementService` email lookups per realm (design §3, §9.1)
  - [ ] 9.2 `POST /api/invitations/bulk` and `CreateManyAsync` (design §9.2)
  - [ ] 9.3 `lookup` returns `organizationOrigin`; join links keep their refusal with the new message (design §9.3, §9.5)
  - [ ] 9.4 Unit tests (bulk); API integration: realm users, a shared-realm user with the same email not reused, bulk results, accept on the shared host 403, acceptance at sign-in under both policies
- [ ] 10. Pages and wrap-up
  - [ ] 10.1 Members › Invite with several emails and the result table; the invite page's redirect to the organization's host (design §11.2, §11.6)
  - [ ] 10.2 Vitest; e2e: an invited person accepts on the host
  - [ ] 10.3 ARCHITECTURE.md (enterprise sign-in, cookies per host, console rights); BUILD_PHASES.md; Jira comment on GU-69
  - [ ] 10.4 All suites and e2e green
  - **Stop: Rob reviews PR 4. Open the PR.**

## After the last merge

- [ ] 11. Switch to main and pull; tick this list; delete merged branches; GU-69 stays In Progress; next: part 3 (walkthrough, `corp-idp`, the enterprise admin guide).
