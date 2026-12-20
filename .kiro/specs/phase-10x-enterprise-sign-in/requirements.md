# Requirements: Enterprise organizations, part 2: sign-in on the organization's host (GU-69)

Part 1 creates an enterprise organization with its own Keycloak realm, its app client and a first-admin invitation. Part 2 lets people sign in on the organization's host (`acme.projecttracker.com`) through that realm only: the first admin by accepting their invitation, everyone else through their company's identity provider, which the first admin connects in the realm's Keycloak console. Part 3 is the walkthrough with a company on `corp-idp`.

**The intended flow (Rob, 2026-12-20).** A company signs up and picks its address, which creates its realm and its first admin (TenantAdmin). The first admin accepts their invitation on the organization's host, registering a password account in the realm. They then connect the company's identity provider (Entra ID, Okta, ...) in the realm's Keycloak console; GroundUp builds no identity provider UI. The company's IT assigns the app to a group in its own system, which refuses everyone else. Staff open the organization's address and sign in with their work account. Keycloak creates their realm account at the first sign-in (its "first broker login"), and GroundUp creates the user and, under Open, the membership. Nobody registers. People outside the company are added as guests in the company's own identity provider.

**Today:**
- The sign-in page, code exchange and ID token check already use the host's realm (`AuthFlowService`, the flow handlers).
- After that, the callback returns 501 `NOT_YET_IMPLEMENTED` on an enterprise host (`LoginFlowHandler`).
- These still use the shared realm only:
  - userinfo (`KeycloakIdentityProviderService.GetUserInfoAsync`);
  - sign-out (`AuthController.Logout`);
  - the sign-in user resolver (`SignInUserResolver.SignInRealm` is null);
  - user lookups by identity (`GetByExternalUserIdAsync`) and by email in invitations and member management.
- `User.ExternalUserId` is unique on its own.
- Invitations and join links refuse enterprise organizations (422 `ENTERPRISE_NOT_SUPPORTED`).
- The realm's registration is open from creation.
- The sign-in cookies (`AuthToken`, `IdToken`) and the CSRF cookie get `Domain=.{default-domain}` when that domain has a dot, so every subdomain shares them.
- Token refresh re-issues GroundUp's own token and never calls Keycloak.

## Decisions (design discussion with Rob, 2026-12-20)

| # | Decision |
|---|---|
| D1 | **Cookies:** an enterprise host writes host-only cookies with names of their own; each host reads only its own. A shared parent-domain cookie arriving at an enterprise host is ignored. |
| D2 | **Join policy:** a `JoinPolicy` column on `Tenant`, `Open` (default) or `PreRegisteredOnly`. Open is safe as the default because registration is closed after the first admin and the company's provider decides who can sign in. A joiner gets the organization's default role when one is set, as join links do today; GroundUp has no built-in Member role, and a membership without a role is normal. |
| D3 | **Pre-registered** means a pending invitation for the person's verified email in that organization; signing in on the host accepts it with its role. |
| D4 | **Accounts** come from the company's identity provider at the first sign-in. GroundUp creates no realm accounts and sends no set-password emails. Invitations pre-assign a role and announce the address. |
| D5 | **Join links** stay refused for enterprise organizations. |
| D6 | **First-admin guard:** the membership is saved first, then registration is closed; a failure to close it is retried in the background. The second acceptance's 409 comes from GroundUp's data. |
| D7 | **Console rights:** the tenant admin gets only `manage-identity-providers` and the view roles the console needs, in their own realm. They cannot change the app client, its keys or the realm's login rules. |
| D8 | **One person, one realm account:** the realm keeps Keycloak's default first broker login, which links a provider account to the existing password account with the same email after the person confirms. |
| D9 | **Break-glass:** when the company's provider is the default, the sign-in still offers a way to the realm's password sign-in. |
| D10 | **People outside the company:** guests in the company's provider. Not planned: password accounts in the realm by invitation, signing in with a shared-realm account. |
| D11 | **Keycloak tokens sent directly as bearer tokens** stay shared-realm only. |

## Requirements

### Requirement 1: Identity per realm

1. A user is identified by realm and `sub`: the unique index on `User.ExternalUserId` becomes unique on (`RealmName`, `ExternalUserId`), with the shared realm (null) counted as one realm.
2. Every lookup by identity takes the realm. A sign-in through a realm finds, claims, merges and creates users of that realm only.
3. Every lookup by email in invitations and member management uses the organization's realm. A shared-realm user never joins an enterprise organization, and an enterprise user never joins a standard organization or another realm's organization.
4. The callback's userinfo call goes to the realm the sign-in went through.
5. Existing data migrates with no change to any user (all current users have distinct `sub`s).

### Requirement 2: Cookies on an enterprise host

1. On an enterprise organization's host, GroundUp writes its sign-in cookies (the auth token, and the ID token kept for sign-out) host-only, under names different from the shared ones. On the other hosts nothing changes. (The CSRF cookie is host-only on every host already.)
2. On an enterprise host GroundUp reads only that host's cookies; the shared cookies are ignored there. On the other hosts the enterprise cookies are never sent (host-only), and the names keep them apart if a browser has both.
3. Signing in or out on an enterprise host neither replaces nor reads the shared host's session, and the reverse.
4. Token refresh on an enterprise host writes the enterprise cookie.
5. A shared-realm token presented on an enterprise host as a bearer token is refused as today (`REAUTH_REQUIRED`).

### Requirement 3: Signing in on the organization's host

1. Sign-in on an enterprise host goes to the organization's realm only, with no picker, and gives a session in that organization.
2. A person with an active membership is signed in.
3. A person with no membership is handled by the join policy (Requirement 4).
4. A person whose membership was deactivated (removed by an admin) is refused with a code that says access was removed. Under Open they are never re-added.
5. A refused person gets no GroundUp session. The page offers to sign out of the realm so they can try another account.
6. The System sign-in (System Admins, shared realm) is not available on an enterprise host. It returns 404 there, and the shared host is the place for it.
7. Sign-out on an enterprise host clears that host's cookies and ends the session in the organization's realm (Keycloak's logout for that realm, with the ID token hint).
8. The organization's session lengths (`auth.session.*`, part 1's realm settings) apply as for standard organizations.
9. The flows that create an organization or join through a link (new organization, simple sign-up, join link) are refused on an enterprise host (404); an enterprise host offers sign-in and invitations only.

### Requirement 4: Join policy and default role

1. `Tenant.JoinPolicy`: `Open` or `PreRegisteredOnly`, default `Open`. Standard organizations have the column but ignore it.
2. **Open:** a person signing in for the first time on the host joins, with the organization's default role when one is set (as a join link does today). A second sign-in creates no second membership, and two first sign-ins of the same person at once create one.
3. **Pre-registered only:** a person with a pending invitation for their verified email joins with the invitation's role, and the invitation is accepted (Requirement 6.4). Anyone else is refused with a code that says they need an invitation, and gets no membership and no GroundUp user.
4. Under either policy, a pending invitation for the person's verified email is accepted at sign-in, with the invitation's role (not the default role).
5. The organization's TenantAdmins and System Admins read and change the join policy through the API. The service enforces this (SDK-first).

### Requirement 5: The first admin

1. Accepting the first-admin invitation on the organization's host works as other invitations do: the person registers in the realm (or signs in if they already have an account), and joins as TenantAdmin.
2. After the membership is saved, the realm's registration is closed. If closing fails, the acceptance still succeeds; a background run closes registration for every enterprise organization whose first admin has accepted and whose realm is still open. Closing is idempotent.
3. Once a first admin has accepted, a new first-admin invitation for the organization returns 409 (the existing one-per-organization index), and opening the accepted link again returns 410 `INVITATION_ALREADY_USED` as for every used invitation. Both are decided from GroundUp's data, whatever Keycloak's state.
4. On acceptance the first admin gets the console rights of D7 in their realm, granted by the provisioning client (which administers the realms it created). The rights follow the TenantAdmin role (Q1): every TenantAdmin of the organization has them, granted when someone becomes TenantAdmin and removed when they stop or are removed, kept in step by the background run of 5.2.
5. A first admin who later signs in through the company's provider with the same email ends up in the same realm account (D8), so the same GroundUp user and the same membership.

### Requirement 6: Invitations for enterprise organizations

1. Invitations to enterprise organizations are allowed. Their links are on the organization's host.
2. The invitee is a pending user of the organization's realm, or an existing user of that realm. Never a user of another realm.
3. Opening an invitation on another host (the shared host, another organization's host) sends the browser to the organization's host. It is not accepted there.
4. On the organization's host, accepting goes to the realm's sign-in, never its registration (registration is closed). The account comes from the company's provider, or is the person's existing realm account. A sign-in under Pre-registered only that matches the invitation's verified email accepts it without the link.
5. An invitation whose email does not match the signed-in account's is not accepted, as today.
6. The invite form takes several emails at once (one per line, or separated by commas), with one role for all of them. Each email gets its own invitation and its own result (created, already a member, already invited, invalid).
7. Invitations are sent through `IInvitationEmailSender`, as today. In development that is the dev Mailbox; in production it is the application's sender until Notifications (GU-44) provides one.
8. Join links for enterprise organizations stay refused (422 `ENTERPRISE_NOT_SUPPORTED`).

### Requirement 7: The company's identity provider

1. The realm's default first broker login flow is kept as Keycloak provides it, including linking an existing account after the person confirms.
2. An organization setting names the company's provider (its alias in Keycloak). When it is set, the organization's sign-in goes straight to that provider (`kc_idp_hint`). The break-glass link, "Sign in with a password account", leaves the hint out and shows the realm's sign-in page (Q2).
3. Only the organization's TenantAdmins and System Admins can change the setting.
4. The enterprise admin guide (part 3) covers connecting a provider, turning on Keycloak's Trust email, naming the provider in GroundUp, and adding guests.

### Requirement 8: Project Tracker

1. Organization settings: **Who can join** (Open, Pre-registered only) and **Company sign-in** (the provider's alias), for TenantAdmins of an enterprise organization.
2. Members › Invite takes several emails and shows a result for each.
3. The refusal pages for Requirement 3.4 and 4.3 say what happened and who to ask, with a sign-out button.
4. The First admin panel (part 1) shows, once the first admin has accepted: registration closed, and the next step, connecting the company's identity provider in Keycloak, with a link to the realm's console.
5. The sign-in page on an enterprise host shows the break-glass link when a provider is named.

### Requirement 9: Logs

1. Sign-ins, joins and refusals on an enterprise host are logged with the organization's id and the user's id, never the email (GU-123, `LogTemplateRulesTests`).
2. Closing registration and granting console rights are logged with the organization's id and realm name, with their result.

### Requirement 10: Tests

1. **Unit:** the resolver per realm; join policy decisions (Open with and without a default role, Pre-registered only, a removed member, a pending invitation); the cookie choice per host; the first-admin guard.
2. **Keycloak integration** (Testcontainers, Keycloak 26.3): closing registration; the console roles granted and nothing more (the person can list and create identity providers in their realm and cannot change the app client); userinfo and logout in an enterprise realm.
3. **API integration** (mock identity provider): sign-in on an enterprise host for each case of Requirements 3 and 4; the two cookies kept apart on a configured multi-label domain; refresh on an enterprise host; invitations per realm and across hosts; several emails at once; the 409; System sign-in refused on an enterprise host; all 7 auth flows.
4. **e2e:** the first admin accepts on the organization's host, and registration is closed afterwards.
5. All existing suites stay green; no test depends on order or fixed ports.

## Out of scope (part 2)

- A company signing in through `corp-idp`, TESTING.md and the enterprise admin guide (part 3).
- Mapping the company's groups to roles (GU-139); removing memberships when the company removes a person (GU-141 SCIM).
- Sign-in by email domain from the shared host.
- Keycloak tokens sent directly as bearer tokens from enterprise realms (D11).
- Password accounts for guests, and signing in to an enterprise organization with a shared-realm account (D10).
- Linking a person's enterprise account to their shared-realm account.

## Questions for Rob (answered 2026-12-20)

| # | Question | Recommendation |
|---|---|---|
| Q1 | Who gets the Keycloak console rights: only the first admin, or everyone who is a TenantAdmin of the organization? (Answered: every TenantAdmin.) | Every TenantAdmin, kept in step by the same background run that closes registration: rights are granted when someone becomes TenantAdmin and removed when they stop or are removed. Otherwise the company is stuck when its first admin leaves. |
| Q2 | How the break-glass works. (a) GroundUp never redirects: Keycloak's page shows a "Sign in with Acme" button above the password form, and the company's staff click it each time. (b) An organization setting names the provider and GroundUp sends people straight to it; "Sign in with a password account" leaves the hint out. (c) The tenant admin sets a default provider in the Keycloak console; Keycloak then always redirects, and the break-glass would need a special address Keycloak supports. (Answered: b.) | (b): staff go straight to their company's sign-in, the way back stays in GroundUp's hands, and the setting is one text field. |
