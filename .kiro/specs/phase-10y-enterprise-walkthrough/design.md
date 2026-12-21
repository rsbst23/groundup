# Design: Enterprise organizations, part 3: the walkthrough (GU-69)

Requirements: `requirements.md` in this folder (approved by Rob, 2026-12-20, with Q1 answered: `dev-setup.ps1` creates the walkthrough's creator, verified).

## 1. Overview

| Area | Today | Part 3 |
|---|---|---|
| Invitation links | Built in `InvitationService.SendAsync` and `FirstAdminInvitations.SendAsync`, handed to `IInvitationEmailSender`, never returned | The same link is also returned once to the caller (§2) |
| The first admin's link for a self-service creator | Only the email; the First admin panel is for System Admins | The creation dialog shows it; the creator may use the First admin panel for their organization until a first admin joins (§3, D8) |
| Who creates enterprise organizations in Project Tracker | `system-admins` (GroundUp's default) | `verified-users`, seeded by Project Tracker (§4) |
| A company's sign-in system in dev | None | `corp-idp`, a second Keycloak import (§5) |
| The walkthrough's creator | None | `dev-setup.ps1` creates a verified shared-realm account (§6) |
| e2e | Part 16 starts with Sam | A company on `corp-idp`, from self-service to a leaver (§7) |
| TESTING.md Part 16, the admin guide | Part 1 only; no guide | §8, §9 |

## 2. Copy link: the API

**The shape.** As join links do (`CreatedJoinLinkDto(Link, Token)`), a write that sends an invitation returns a wrapper; reads keep returning `InvitationDto`, which has no link field, so no list or read can ever carry one.

```csharp
/// The invitation just sent and its accept link, returned once to whoever sent it (GU-69 part 3).
public sealed record SentInvitationDto(InvitationDto Invitation, string AcceptUrl);
```

The full link is returned, not the token, because an enterprise organization's link is on its own host (`InvitationLinks.GetAcceptUrlTemplateForAsync`), which the client cannot rebuild.

| Endpoint | Returns today | Returns |
|---|---|---|
| `POST /api/invitations` | `InvitationDto` | `SentInvitationDto` |
| `POST /api/invitations/{id}/resend` | `InvitationDto` | `SentInvitationDto` |
| `POST /api/invitations/bulk` | items with `Invitation` | items also with `AcceptUrl` (null unless `created`) |
| `POST /api/organizations/enterprise` | `EnterpriseOrganizationDto` | plus `FirstAdminAcceptUrl` |
| `POST .../{tenantId}/first-admin-invitation` and `.../resend` | `InvitationDto` | `SentInvitationDto` |
| Every `GET` | unchanged | unchanged (no link) |

`IInvitationService.CreateAsync` and `ResendAsync`, and `IEnterpriseOrganizationService.CreateFirstAdminInvitationAsync` and `ResendFirstAdminInvitationAsync`, return `SentInvitationDto`. This changes the response of four endpoints (the invitation moves under `invitation`); the only client is Project Tracker's web app, updated in the same PR, and GroundUp has no published release yet.

**Where the link comes from.** `InvitationService.SendAsync` and `FirstAdminInvitations.SendAsync` already build it with `InvitationLinks.Build`; they return it, and the email is still handed to the sender as today. Nothing logs it: the response is not logged (request logging logs method, path and status only), and the existing rule stays that only the Development sender may log a link.

**Permissions** are unchanged: whoever may create or resend sees the link of what they just sent.

## 3. Copy link: the pages

A shared `CopyLinkField` (from `ShowLinkDialog`'s field, copy button and clipboard fallback), used by:
1. **Members › Invite** result table: each `created` row gets a **Copy link** button; a note above the table: "Copy each link now and send it to the person: it is not shown again. Resend gives a new one." In Development the Mailbox note stays.
2. **Invitations › Resend:** the success notice becomes a small dialog with the new link and **Copy link** (`ShowLinkDialog` generalised: a title and a warning text as props; join links keep their wording).
3. **Create an enterprise organization** dialog, after creating: the first admin's link with **Copy link**, under "An invitation was sent to its first admin, …", with "Send this link to the first admin. It is not shown again; **First admin** › **Resend** gives a new one."
4. **First admin panel:** after **Invite** and **Resend**, the link with **Copy link**.

## 4. Self-service creation in Project Tracker (D3)

**The first admin's invitation for its creator (D8, new, for Rob to confirm).** A self-service creator is not a System Admin, so today they could not resend a link they did not copy, and would have to contact staff. The first-admin endpoints (`GET`, `POST`, `resend`, `revoke` under `/api/organizations/enterprise/{tenantId}/first-admin-invitation`, and `realm-status`) allow, besides System Admins, **the person who created the organization, while no first admin has joined**. `Tenant.CreatedBy` (the audit field, the creator's user id) already identifies them, as `auth.enterprise.max-per-creator` counts by it; the check is in `EnterpriseOrganizationService` (the service is the security boundary). Once a first admin has joined, only System Admins (and the organization's own admins, through its Members and Invitations pages) manage it.

The creator finds their organizations on the Session page: `CreateEnterprisePanel` lists the enterprise organizations they created (`GET /api/organizations/enterprise/created-by-me`: id, name, address, first admin status), each with a **First admin** button opening the existing panel.

**Seeding.** A new `ProjectTrackerSettingsSeeder` (`ProjectTracker.Api/Data`, every environment) writes `auth.enterprise.creation` = `verified-users` at System when there is no value or an empty one, the same rule as `DevSettingsSeeder` (which gets the shared write in a small `SystemSettingSeeding` helper both use). `DevSettingsSeeder` adds `auth.enterprise.max-per-creator` = `50`, the same as the dev `auth.enterprise.max-organizations`.

An existing dev database where someone set `auth.enterprise.creation` explicitly keeps that value; TESTING.md's S0 check for Part 16 shows how to set it (§8).

## 5. `corp-idp` (Requirement 2)

`apps/ProjectTracker/keycloak/corp-idp.json`, mounted by `docker-compose.keycloak.yml` next to `realm.json` (`/opt/keycloak/data/import/corp-idp.json`). Keycloak's `--import-realm` imports a realm that does not exist yet on every start, so `docker compose ... restart keycloak` (or the next start) adds it to an existing environment; `dev-reset.ps1` gets it as before.

- **Realm** `corp-idp`, display name "Corp (dev identity provider)", login with username or email, no registration, `sslRequired: none` (dev only, like `realm.json`).
- **Client** `groundup-broker`: confidential OpenID Connect, standard flow only, secret `corp-idp-dev-secret` (dev only, written in the file and in `keycloak.md`), redirect URIs `http://localhost:8080/realms/*` (Keycloak allows a trailing wildcard; it covers every dev realm's `/broker/{alias}/endpoint`), scopes `openid email profile`.
- **Employees**, each enabled, email verified, password `Corp123!Corp`:

| Username | Name | Email | Used by |
|---|---|---|---|
| `acme-admin` | Ada Admin | `robertsbeck1979+acme-admin@gmail.com` | the walkthrough's first admin (linking) |
| `ana` | Ana Employee | `robertsbeck1979+corp-ana@gmail.com` | joins under Open, works |
| `ben` | Ben Employee | `robertsbeck1979+corp-ben@gmail.com` | invited people only |
| `leo` | Leo Leaver | `robertsbeck1979+corp-leo@gmail.com` | the leaver (TESTING.md) |

Gmail plus addresses, as elsewhere in TESTING.md, so a `.env` that points Keycloak at real SMTP still delivers the one email the walkthrough's realms send (the first admin's registration check).

The e2e tests use their own employees, created per run through Keycloak's admin API in `corp-idp` (`ensureKeycloakUser(user, 'corp-idp')`), so they never depend on what TESTING.md runs did to the fixed ones (Requirement 4.8).

`keycloak/keycloak.md` gets a `corp-idp` section: what it is for, the client and secret, the table, and how to add it to an existing environment.

## 6. The walkthrough's creator (Q1, option c)

`dev-setup.ps1` creates or updates, in the shared realm `project-tracker`, the account `robertsbeck1979+owner@gmail.com` / `Owner123!Owner` (Olive Owner), enabled and email verified, through the Keycloak admin API it already uses. The step runs every time, including when setup is already complete (it comes before the "Setup is already complete" exit), and is idempotent. The account gets a GroundUp user on its first sign-in like anyone else; it belongs to no organization until it creates one.

## 7. e2e (Requirement 4)

`e2e/enterprise.spec.ts` keeps 16.1 to 16.9 (Sam's path, with Copy link checks added where the dialogs changed) and adds a second serial block, **Part 16B: a company on corp-idp**, with its own organization, cleaned up the same way:

1. A new person (verified, `ensureKeycloakUser`) signs in and creates the organization from the Session page; the dialog shows the first admin's link, which the test reads from the field (not the Mailbox).
2. The first admin (an employee of `corp-idp` and a password account of the realm, both with the same email) accepts on the host and registers; registration closes.
3. `connectCorpIdp(realm)` in `e2e/support/keycloakAdmin.ts` creates the identity provider through `POST /admin/realms/{realm}/identity-provider/instances`: alias `corp`, `oidc`, the discovery values of `corp-idp`, client `groundup-broker` and its secret, client authentication by posted secret, **Trust email** on, sync mode Import. The first admin enters `corp` on Organization › Sign-in.
4. An employee opens the host, lands on `corp-idp`'s login (the hint), signs in, and is in the organization with the default role (a role made by the first admin and set as default, as TESTING.md does); they create a project and an issue.
5. The first admin signs out, signs in through `corp-idp`, and confirms the link to their existing account (§10, R1); `/auth/me` shows the same user id and Tenant Admin role as before.
6. **Sign in with a password account** shows the realm's password form (the URL is the realm's login, not `corp-idp`'s).
7. An employee is disabled in `corp-idp` (`setKeycloakUserEnabled(user, false, 'corp-idp')`); in a fresh browser, signing in on the host stops at `corp-idp` with Keycloak's "Account is disabled" and no session is made.

## 8. TESTING.md Part 16 (Requirement 5)

Rewritten as **Part 16: Enterprise Organizations (GU-69)**, in this order (numbers final when written):

- **Setup (S0 check):** Keycloak has the `corp-idp` realm (http://localhost:8080/realms/corp-idp answers), Olive can sign in, and gear › System **Settings** › **Who May Create Enterprise Organizations** is `verified-users` (set it if not). If `corp-idp` is missing: ask the person to restart Keycloak; if Olive is missing: ask them to run `.\scripts\dev-setup.ps1`.
- **Names each run:** organization `Acme {MMddHHmm}` (the current local date and time, e.g. `Acme 12201530`), whose suggested slug is `acme-12201530`; a refusal "An organization already uses this slug" means wait a minute and use the new time.
- 16.1 Olive creates Acme from the Session page and copies the first admin's link (`robertsbeck1979+acme-admin@gmail.com`).
- 16.2 Its realm (as today), and Olive's **First admin** panel on the Session page.
- 16.3 Ada accepts on `http://acme-….localhost:5173` in a private window, registers with `Corp123!Corp`, and confirms her email in Mailpit; registration closes.
- 16.4 Ada opens the realm's console from Organization › Sign-in, signs in, and adds **OpenID Connect v1.0**: every field named (alias `corp`, display name `Corp`, discovery URL, client authentication **Client secret sent as post**, client ID, secret), then **Trust email** on and **Save**. She also sees what she cannot do (no **Clients** or **Realm settings** changes).
- 16.5 Ada makes a **Member** role, sets it as the organization's default, enters `corp` on Organization › Sign-in and saves.
- 16.6 Ana signs in on the host through Corp, is a Member, and creates a project and an issue.
- 16.7 Invited people only: Ada switches the policy; she invites `robertsbeck1979+corp-ben@gmail.com` (and one more address on another line), copies Ben's link, opens it on `http://localhost:5173/invite/…` and sees it move to the host; Ben signs in through Corp and has the invited role. Leo (not invited) is refused with Sign out.
- 16.8 Ada removes Ana; Ana's next sign-in is refused (`ACCESS_REMOVED`).
- 16.9 **Sign in with a password account** reaches the realm's password form.
- 16.10 Ada signs in through Corp and links her accounts (the screens Keycloak shows, R1).
- 16.11 Leo leaves: as the Keycloak admin, disable Leo in `corp-idp`; his sign-in stops at Corp.
- 16.12 Sam's path (System › Organizations, Resend, Revoke, a slug in use), shortened from today's 16.1 to 16.5.
- **Starting mid-part** and **What it leaves behind** (each run's realm and organization stay until offboarding, GU-126; the dev limit is 50 organizations; `dev-reset.ps1` clears them).

Steps that are already Ada's in the Keycloak console use the Keycloak 26.3 labels, checked while writing.

## 9. The admin guide (Requirement 6)

`docs/enterprise-admin-guide.md`, written to a customer's IT admin, product-neutral ("the app", with Project Tracker's addresses as examples): the sections of Requirement 6, the console steps of 16.4 in general form, a table of what the console rights allow, the Trust email warning (without it, invitations do not match at sign-in, but the link still works), and pointers to Microsoft's and Okta's documentation for registering an OpenID Connect app (redirect URI `{keycloak}/realms/{realm}/broker/{alias}/endpoint`). ARCHITECTURE.md links to it from Enterprise Organizations.

## 10. Risks

| # | Risk | Handling |
|---|---|---|
| R1 | The first broker login's linking screens depend on the realm's settings: with SMTP configured, Keycloak may first offer to confirm by email before re-authentication | Checked against Keycloak 26.3 while building §7.5; the e2e and TESTING.md follow the screens it shows. Part 2's test already pins the flow to the default with `idp-confirm-link` |
| R2 | The realm console may need a view role the part 2 rights do not include, for the Identity providers pages | Found in 16.4 while writing it; if so, part 2's minimal set gets that role (and its test), recorded in ARCHITECTURE.md |
| R3 | A realm session keeps a leaver signed in until it ends | The leaver steps use a fresh browser; the guide says the realm session and GroundUp's session last their lifetimes, and removing the membership ends access at once (D6) |
| R4 | `corp-idp`'s wildcard redirect lets any dev realm use it | Dev only; never mounted outside `docker-compose.keycloak.yml` |
| R5 | Four endpoints change their response | Only Project Tracker's web app uses them, updated in the same PR |

## 11. Testing

- **Unit:** the link returned by create, resend and bulk, and absent from reads; the creator's access to the first-admin endpoints (allowed while no admin joined, refused after, refused to others); `ProjectTrackerSettingsSeeder` keeps an existing value.
- **Integration:** `SentInvitationDto` from the endpoints, the link on the host for an enterprise invitation; creation returns the first admin's link; the creator's access through the API; `created-by-me`.
- **Vitest:** the copy field's fallback; the result table's links.
- **e2e:** §7, and the changed dialogs in 16.1 to 16.9.
- **TESTING.md:** run once end to end while writing it, from a reset environment and again on the same data.

## 12. PRs

1. **Copy link and self-service, the API:** `SentInvitationDto`, the endpoints, the creator's access and `created-by-me`, the seeders; unit and integration tests.
2. **Copy link and self-service, the pages:** the copy field, the four places of §3, the Session page list; Vitest; e2e 16.1 to 16.9 updated.
3. **`corp-idp` and the company e2e:** the import file, `keycloak.md`, `dev-setup.ps1`'s creator, the Keycloak helpers, Part 16B.
4. **The walkthrough and the guide:** TESTING.md Part 16, `docs/enterprise-admin-guide.md`, ARCHITECTURE.md, BUILD_PHASES.md; GU-69 to Done after the merge.
