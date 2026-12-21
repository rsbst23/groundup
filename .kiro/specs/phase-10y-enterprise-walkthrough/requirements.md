# Requirements: Enterprise organizations, part 3: the walkthrough (GU-69)

Parts 1 and 2 built enterprise organizations: a realm per customer, the first admin, and sign-in on the organization's host through the company's own identity provider. Part 3 proves the whole journey the way a customer would take it, with no staff involved: someone signs up and creates their company's organization, its first admin connects the company's sign-in system, and the company's staff sign in and work. It adds a pretend company sign-in system for development and tests (`corp-idp`), a way to hand out invitation links before email exists, the e2e tests, the manual walkthrough in TESTING.md, and a guide for a customer's IT admin.

**Today:**
- Nothing plays the company's sign-in system in development, so no test signs anyone in through a connected provider end to end.
- Invitation links are never shown: the API stores only the token's hash and never returns the link. Outside Development the link goes nowhere (`LoggingInvitationEmailSender` logs a warning without it), so a production admin cannot get an invitation to anyone until email exists (GU-64). This includes the first admin's invitation.
- Creating an enterprise organization is for System Admins only (`auth.enterprise.creation` = `system-admins`, GroundUp's default). With `verified-users`, anyone with a verified email creates one, at most `auth.enterprise.max-per-creator` (1) each.
- TESTING.md Part 16 covers part 1 only, and its introduction says part 2 is not built.

## Decisions (backlog review with Rob, 2026-12-20)

| # | Decision |
|---|---|
| D1 | **Copy link:** the person who creates or resends an invitation sees its link once, with a Copy button, for every organization (standard and enterprise). The link works only for the invited email, so showing it to the sender adds little risk. It is the way to hand out invitations until email exists. |
| D2 | **`corp-idp`** is a Keycloak realm that plays a company's sign-in system (Entra ID, Okta) in development and tests only. It is a second Keycloak import file next to `realm.json`. It never creates organizations or anything a customer has: those are made at runtime, by signing up. |
| D3 | **Self-service:** Project Tracker sets `auth.enterprise.creation` to `verified-users`; GroundUp's default stays `system-admins`, since each organization costs a Keycloak realm and each consuming app decides. The walkthrough and e2e create the organization the way a customer does, as an ordinary signed-in person. |
| D4 | **Connecting `corp-idp`:** in TESTING.md the first admin does it by hand in the realm's Keycloak console, which also proves the console rights; the e2e tests do it through Keycloak's admin API. |
| D5 | **The admin guide** is `docs/enterprise-admin-guide.md`, written for any app built on GroundUp, with Project Tracker as the example. |
| D6 | **Leavers:** removing someone in the company's sign-in system stops their next sign-in; their GroundUp session lasts until `auth.session.absolute-lifetime-minutes`; removing the membership ends it at once. Documented, nothing built (SCIM, GU-141, automates it). |
| D7 | **TESTING.md is run by an agent too** (Rob gives it to Claude to go through the manual steps). Every step names exact addresses, accounts, passwords, buttons and fields, needs no judgement, and still works on a second run against the same data. |

## Requirements

### Requirement 1: Copy link

1. Creating invitations (one or several) returns each new invitation's accept link to the caller, once, in the response. Resending returns the new link the same way.
2. The link is never stored (only the token's hash, as today), never logged outside Development, and never returned by any list or read.
3. Members › Invite shows a **Copy link** button on each created invitation in the result table; Resend shows the new link with **Copy link**.
4. Creating an enterprise organization returns its first admin's accept link to the creator, who sees it with **Copy link** in the creation dialog. The First admin panel shows the link with **Copy link** after **Invite** and **Resend**.
5. An invitation sent earlier has no link to show; **Resend** gives a new one (the old link stops working, as today).
6. The permissions are those of the action: `auth.invitations.create` to create, `auth.invitations.update` to resend; for the first admin, what creating and the panel already require.

### Requirement 2: `corp-idp`, a pretend company sign-in system

1. A Keycloak realm `corp-idp`, imported from `apps/ProjectTracker/keycloak/corp-idp.json` by the dev Keycloak (`docker-compose.keycloak.yml`), never by a production setup.
2. It has a confidential OpenID Connect client that any dev enterprise realm can connect to (its redirect URIs cover every realm's broker endpoint on `localhost:8080`), with a fixed dev-only secret written in the file and in the docs.
3. It has a few employees with verified emails and known passwords, the same on every machine, including one whose email is the walkthrough's first admin (for linking, Requirement 4.5).
4. An existing dev environment gets it by restarting Keycloak, with no reset: Keycloak imports a realm that does not exist yet on every start.
5. `keycloak/keycloak.md` describes it: what it is for, its client, its secret and its employees.

### Requirement 3: Self-service creation in Project Tracker

1. Project Tracker sets `auth.enterprise.creation` = `verified-users` at System on startup, in every environment, without replacing a value an admin set later.
2. In Development, `auth.enterprise.max-per-creator` is raised so the same test person can create an organization on every run (production keeps GroundUp's default of 1).
3. The walkthrough's creator has a verified email in the shared realm by steps TESTING.md spells out.

### Requirement 4: e2e, a company on `corp-idp`

In `e2e/enterprise.spec.ts`, after the existing tests or replacing their setup where it overlaps:
1. An ordinary signed-in person (not a System Admin) creates the enterprise organization from the Session page and copies the first admin's link.
2. The first admin accepts on the host and registers; registration closes.
3. A helper connects `corp-idp` to the organization's realm through Keycloak's admin API (as the guide tells an admin to, with Trust email on), and the first admin names it on Organization › Sign-in.
4. An employee opens the host, goes straight to `corp-idp`, signs in, and joins under Open with the default role; they create a project and an issue on the host.
5. The first admin signs in through `corp-idp`; Keycloak links the provider account to their password account after they confirm, and they are the same GroundUp user (same memberships and roles).
6. **Sign in with a password account** reaches the realm's password form.
7. An employee disabled in `corp-idp` cannot sign in again.
8. The tests clean up as Part 16 does today (the organization's realm deleted, the organization soft-deleted); `corp-idp` is left as it is, and the tests do not depend on what earlier runs left there.

### Requirement 5: TESTING.md Part 16, the walkthrough

1. Part 16 covers parts 1 to 3, in order: create the organization as an ordinary person (self-service) and as Sam; the realm; the first admin accepts on the host and registration closes; the first admin opens the realm's console and connects `corp-idp` (each field and button named); Organization › Sign-in (the provider, the join policy); an employee signs in under Open and works; invited people only (an invitation accepted at sign-in, someone else refused); several invitations at once with **Copy link**, and a link opened on the shared address moving to the host; a removed member refused; the password sign-in link; the first admin's two accounts linked; a leaver disabled in `corp-idp`.
2. Each step meets D7. A step that needs a new name each run (an organization, a slug) says exactly how to choose it.
3. The section **Starting mid-part** says which steps need which earlier ones, and what to do when the dev data already has an organization from an earlier run.
4. The part says what it leaves behind (realms and organizations, until offboarding, GU-126).

### Requirement 6: The enterprise admin guide

`docs/enterprise-admin-guide.md`, for a customer's IT admin, covering:
1. Creating the organization and accepting the first admin's invitation.
2. Opening the realm's console, and what the admin can and cannot change there.
3. Connecting the company's sign-in system: OpenID Connect and SAML in general, with pointers for Entra ID and Okta; turning on **Trust email**; and naming the provider in the app.
4. Who gets in: the join policies, invitations and **Copy link**, the default role.
5. The password sign-in as the way back when the company's provider is misconfigured or down.
6. The first admin's password account and company account becoming one.
7. People outside the company as guests in the company's sign-in system.
8. Leavers (D6).

### Requirement 7: Wrap-up

1. ARCHITECTURE.md records Copy link and self-service in Project Tracker; BUILD_PHASES.md marks part 3 built; Keycloak's `keycloak.md` covers `corp-idp`.
2. The GU-69 description is brought up to date (the default role is not required; every TenantAdmin gets the console rights; Copy link), and GU-69 moves to Done after the last PR merges.
3. All suites and e2e pass.

## Out of scope

- Sending invitations by email (GU-64, the Notifications module).
- Offboarding an organization and deleting its realm (GU-126).
- Group-based joining (GU-139), people without email (GU-140), SCIM (GU-141), MFA (GU-142).

## Open questions

| # | Question |
|---|---|
| Q1 | How the walkthrough's creator gets a verified email in the shared realm (Requirement 3.3): dev Keycloak sends no verification email by default (`KC_VERIFY_EMAIL` false), so a person who signs up is unverified. The design checks the options, for example verifying the account in the Keycloak console, or turning on verification in dev with Mailpit. |
