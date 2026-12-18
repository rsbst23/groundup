# Requirements: Enterprise organizations, part 1: creating one (GU-69)

An enterprise organization gets its own Keycloak realm, so its users, passwords, sessions, signing keys, identity provider settings and login rules are its own: no customer knows anything of another, and offboarding a customer deletes its realm. Standard organizations stay in the shared realm. GU-69 has three parts; this is part 1, creating an enterprise organization with its realm, its app client and the invitation for its first admin. Part 2 is signing in on the organization's host; part 3 is the walkthrough.

Purpose (Rob): enterprise-grade isolation between customers, a deployment that can pass FedRAMP with FIPS-validated cryptography, for customers that sign in with email and those that do not.

Today: `Tenant.TenantType` (Standard, Enterprise) and `Tenant.RealmName` exist; `IIdentityProviderAdminService` can create realms and clients but nothing calls it; `POST /auth/organizations` creates standard organizations only; signing in on an enterprise host returns 501; invitations and join links refuse enterprise organizations (422 `ENTERPRISE_NOT_SUPPORTED`). The setup wizard's `keycloak-bootstrap` step signs in to Keycloak's master realm once to create the shared realm's admin client.

## Decisions (backlog review and design discussion with Rob, 2026-12-18)

| # | Decision |
|---|---|
| D1 | **A realm per enterprise customer.** Rejected: Keycloak Organizations (one realm, an organization per customer), which would share one user list, one set of signing keys and one admin console across customers. Accepted cost: a few hundred realms per Keycloak cluster; beyond that, another cluster (later). |
| D2 | **Who creates one:** a setting, System Admins only (the default) or any signed-in person with a verified email, with a cap per deployment that applies to everyone. |
| D3 | **Keycloak credential:** a second admin client, in the master realm, whose only role is `create-realm`; Keycloak gives it admin rights over the realms it creates. The shared realm's admin client is unchanged. |
| D4 | **Identity:** one GroundUp user per realm account (realm and `sub`). Linking an enterprise account to the same person's shared-realm account is a later story. (Built in part 2.) |
| D5 | **First admin:** an invitation with TenantAdmin to the first admin's email. Registration in the realm is open until it is accepted, then closed; a second acceptance returns 409. (Acceptance is part 2.) |
| D6 | **The code:** `EnterpriseOrganizationService` in `GroundUp.Auth.Services` runs the steps; everything Keycloak-specific stays in `GroundUp.Auth.Keycloak` behind `IIdentityProviderAdminService`. |
| D7 | **Realm name from the organization's id** (`org-{id}`, shortened), never the slug: the realm name is in every token the realm issues, so it cannot change, while slugs can; it also does not reveal the customer. The organization's name is the realm's display name. |
| D8 | **One endpoint**, `POST /api/organizations/enterprise` (name, slug, first admin's email), for System Admins always and for anyone when D2's setting allows. Project Tracker's System › Organizations page gets the form. |
| D9 | **Order and crash safety:** the organization is written first as Provisioning; then the realm, its client, the first-admin invitation; then Active. A failed step undoes the finished ones, newest first. A background sweep cleans up organizations left in Provisioning. |
| D10 | **Secure realm defaults**, set in code: brute-force lockout, a password policy, email verification, Keycloak's events and admin events recorded, session idle and maximum from the organization's session settings, registration open only until the first admin accepts. |
| D11 | **Secure client defaults:** authorization code with PKCE (S256) required; no implicit flow, no password grant; exact redirect addresses on the organization's host only, no wildcard paths; short tokens, refresh tokens rotated. |
| D12 | **Order with GU-143** (`private_key_jwt` and PAR): GU-69 part 1, then GU-143 (which switches every client, the shared realm's and these), then part 2. Part 1 creates realm clients the way the shared realm's client is configured today. |
| D13 | **The first-admin invitation** is created in part 1, goes through the existing invitation sender (the dev Mailbox in development), and links to the organization's host (`{slug}.localhost:5173/invite/{token}` in dev). Part 1's walkthrough ends with the invitation in the Mailbox. |

## Requirements

### Requirement 1: Settings

1. `auth.enterprise.creation` (System level): who may create an enterprise organization, `system-admins` (default) or `verified-users` (anyone signed in whose email the identity provider verified).
2. `auth.enterprise.max-organizations` (System level): the most enterprise organizations the deployment holds, counting those in Provisioning; default 50. No one, System Admins included, can go past it.
3. `auth.enterprise.password-min-length` (System level): the minimum password length of new enterprise realms, default 15 (NIST SP 800-63B revision 4 for a password used alone); no composition rules.
4. All three are seeded as setting definitions with descriptions, editable by System Admins only.

### Requirement 2: The provisioning credential

1. The setup wizard's `keycloak-bootstrap` step also creates, in the master realm, a service-account client (its id named by the application, like the admin client today) whose only role is `create-realm`, and stores its id and secret as System settings; the secret is stored as a secret setting (encrypted at rest).
2. The step stays idempotent: a second run reuses the client, re-checks its roles (adding a missing `create-realm`, removing any other role), and keeps the stored secret in step with Keycloak's.
3. The credential is optional for the deployment: without it the API starts, standard organizations work, and creating an enterprise organization returns 422 `ENTERPRISE_NOT_CONFIGURED`.
4. The provisioning client is used only to create, configure and (when undoing) delete realms it created, and to create their clients. Everything else keeps using the shared realm's admin client.
5. The credential never appears in logs, responses or error messages.

### Requirement 3: Creating an enterprise organization

1. `POST /api/organizations/enterprise` with `name`, `slug` and `firstAdminEmail`.
2. **Who:** a System Admin, or, when `auth.enterprise.creation` is `verified-users`, any signed-in person whose email is verified. Others get 403 with the existing code that says why: `SYSTEM_ADMIN_REQUIRED`, or `EMAIL_NOT_VERIFIED` when self-service is allowed but the email is not verified.
3. **Validation (400 `VALIDATION_FAILED` with field errors):** name required, at most 200 characters; slug follows the existing slug rules (format, length, reserved words, GU-117); a valid email address.
4. **Conflicts:** a slug already used by any organization, in any state, gives 409 `SLUG_COLLISION` (the existing code; unlike a standard organization's, the slug is not changed to a free one, because it is the organization's host). The cap gives 422 `ENTERPRISE_LIMIT_REACHED`.
5. **Success:** 201 with the organization (id, name, slug, type Enterprise, status Active, its host address) and that the first-admin invitation was sent. The realm name and other Keycloak details are not in the response.
6. The person who creates the organization does not become its member: the organization's members come from its realm (D4). A self-service creator who wants to be its first admin gives their own email as `firstAdminEmail`.
7. The service enforces all of this (SDK-first): an application calling `EnterpriseOrganizationService` directly gets the same checks.

### Requirement 4: The realm

1. Named from the organization's id (D7), display name the organization's name, enabled.
2. Defaults (D10): brute-force detection on (lockout after repeated failures, with waits that grow); a password policy (minimum length from `auth.enterprise.password-min-length`, not the username, not the email, recent passwords not reused, no composition rules); verify email on; login with email allowed; user registration on (until the first admin accepts, part 2); events and admin events recorded with a retention period; SSO session idle and maximum from the organization's resolved `auth.session.*` settings.
3. The realm's signing keys are Keycloak's defaults for a new realm, using FIPS-approved algorithms (RS256 or stronger).
4. Email delivery for the realm (verification and password reset emails) uses the same SMTP settings as the shared realm.

### Requirement 5: The realm's app client

1. One OpenID Connect client in the new realm, with the client id the shared realm's app client has (so GroundUp needs no per-realm client id).
2. Configured as the shared realm's app client is today (D12), with: standard flow (authorization code) only; implicit flow, direct access grants (password) and device flow off; PKCE required with `S256`.
3. Redirect addresses: exactly the organization's host callback (`https://{slug}.{default-domain}/...`, `http://{slug}.localhost:5173/...` in development, from the same configuration that gives the shared client its addresses); the same for post-logout redirect and web origins. No wildcard in paths.
4. Token lifetimes from GroundUp's settings, refresh tokens rotated (a refresh token works once).

### Requirement 6: Order, undo and crash safety

1. Steps: (a) the organization saved, type Enterprise, status Provisioning, its realm name set; (b) the realm created; (c) the client created; (d) the first-admin invitation created and sent; (e) the organization set Active.
2. A failure at any step undoes the finished steps, newest first: the invitation removed, the realm deleted (which removes its client), the organization removed. The request returns the failure (502 `IDP_ERROR` for Keycloak, 500 otherwise); nothing is left behind.
3. An undo step that itself fails is logged with the organization's id and realm name and left to the sweep (7.4); the request still returns its original failure.
4. A background sweep (a `BackgroundRun`, like the sign-in state sweeper) finds organizations in Provisioning for longer than a configured time (default 10 minutes), deletes their realm if it exists, and removes them. It is idempotent and safe to run on several instances at once.
5. While Provisioning, an organization is not listed to anyone but System Admins, its host does not resolve to it, and its slug stays taken.
6. Two requests with the same slug at the same time: one succeeds, the other gets 409 `SLUG_COLLISION` (the unique index decides), and the loser creates no realm.

### Requirement 7: The first-admin invitation

1. An invitation of a first-admin kind for the new organization, to `firstAdminEmail`, with the TenantAdmin role, expiring like other invitations.
2. Its link is on the organization's host: the accept URL with the organization's host in place of the shared host (`{slug}.localhost:5173/invite/{token}` in development). How the accept-URL setting expresses the host is decided in design.
3. Sent through `IInvitationEmailSender` (the dev Mailbox in development).
4. Acceptance does not re-check its creator's permission (the creator may be a System Admin or a self-service creator who is not a member). Only one first-admin invitation can be pending or accepted per organization.
5. System Admins can resend or revoke it (a revoked one can be replaced by a new one while the organization has no admin).
6. Other invitations and join links for enterprise organizations stay refused (422 `ENTERPRISE_NOT_SUPPORTED`) until part 2.

### Requirement 8: Seeing enterprise organizations

1. The System organizations list shows each organization's type (Standard, Enterprise) and, for System Admins, an enterprise organization's status (Provisioning, Active).
2. A self-service creator sees the result of their request (the 201 response), but the organization is not in their organizations list, since they are not a member.
3. Logs and spans of provisioning carry the organization's id and realm name, never the first admin's email (GU-123, `LogTemplateRulesTests`).

### Requirement 9: Project Tracker

1. System › Organizations: **New enterprise organization** (name, slug with the existing suggestion, first admin's email), showing field errors and refusals as the other forms do.
2. When `auth.enterprise.creation` is `verified-users`, the same form is offered on the **Session** page next to **Create an organization**.
3. The dev setup script creates the provisioning credential (through the wizard step), so a reset gives a working stack.
4. In Development, Project Tracker's `DevSettingsSeeder` sets `auth.enterprise.password-min-length` to 8, so the one dev password everyone uses (`!Password1`, 10 characters) works in enterprise realms too. The shared dev realm has no password policy and is unchanged.

### Requirement 10: Tests

1. **Unit:** the service's checks (who, validation, cap, conflicts), the order and undo of the steps with a substitute identity provider, the sweep.
2. **Integration with a real Keycloak** (the existing Testcontainers fixture, Keycloak 26.3): a created realm has the defaults of Requirement 4 and a client with those of Requirement 5; a failure after the realm leaves no realm; the sweep removes a stuck organization and its realm; the provisioning client has only `create-realm`; the wizard step is idempotent.
3. **API integration** (mock identity provider): the endpoint's status codes and body, self-service on and off, the cap, two concurrent requests with one slug, Provisioning organizations hidden.
4. All existing suites stay green; no test depends on order or fixed ports.

## Out of scope (part 1)

- Signing in on the enterprise host, accepting the first-admin invitation, closing registration, the join policy (part 2).
- `private_key_jwt` and PAR for the clients (GU-143, before part 2).
- Deleting an enterprise organization and its realm (offboarding, GU-126); deactivating keeps the realm.
- Sign-in by email domain from the shared host, Keycloak console rights for enterprise admins, connecting the customer's identity provider through GroundUp (the System Admin configures it in Keycloak for now; part 3 shows it with `corp-idp`).
- A second Keycloak cluster for more realms.

## Questions for Rob

| # | Question | Recommendation |
|---|---|---|
| Q1 | The realm's minimum password length (answered: 15, and the dev environment allows `!Password1`). NIST SP 800-63B (revision 4, the guidance FedRAMP follows) asks for at least 15 characters when the password is the only factor and 8 when MFA is also used, and no composition rules (no "one digit, one symbol"). | 15 by default (MFA is not required yet, GU-142), a System setting to change it, no composition rules. |
| Q2 | The cap's default (Requirement 1.2; answered: 50). | 50: well below the few hundred a Keycloak cluster handles, and a System Admin can raise it. |
