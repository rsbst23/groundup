# Keycloak for local development

Keycloak needs no manual setup in Project Tracker's dev environment. Everything is code. Paths are relative to `apps/ProjectTracker/`, except `scripts/` at the repo root:

| What | Where |
|---|---|
| The `project-tracker` realm, user registration, "Forgot password", login with email, session limits (idle 30 minutes, max 8 hours) | `keycloak/realm.json` |
| `project-tracker-app` (the client the app signs in with; confidential, the API authenticates with signed JWTs against its own keys, which the setup wizard adds, and every authorization request is pushed first (PAR), GU-143): redirect URIs, post-logout URIs and web origins for ports 5000, 5001, 5117, 7295, 5173, and for the subdomain tests (`my-test-org.projecttracker.test`, `second-org.projecttracker.test` on 5000 and 5173) | `keycloak/realm.json` |
| `project-tracker-admin` (the app's admin client, `GroundUp:Setup:Keycloak:AdminClientId` in `appsettings.json`): created in the `project-tracker` realm by the wizard's Keycloak step, which signs in with the master login (admin / admin) and gives it the API's public keys; it has no secret (GU-143) | `scripts/dev-setup.ps1` |
| Email (verification, password reset): Mailpit by default, any SMTP server through `.env` | `keycloak/realm.json` placeholders, values in `docker-compose.keycloak.yml` |
| "Verify email" on or off | `KC_VERIFY_EMAIL` |
| Mailpit, the local mail catcher (inbox at http://localhost:8025) | `docker-compose.keycloak.yml` |
| The app's side: the setup wizard (app identity, identity provider, admin client, first admin) | `scripts/dev-setup.ps1` |
| The login theme `project-tracker` (GU-167): Keycloak's pages in the app's look, light and dark | `keycloak/themes/project-tracker/`, mounted by `docker-compose.keycloak.yml`; selected by `realm.json` and, on existing realms, by `scripts/dev-setup.ps1` |

## The login theme

`keycloak/themes/project-tracker/login/` is a theme on top of Keycloak 26's own `keycloak.v2` (PatternFly 5). It has no
copied templates: only a stylesheet (`resources/css/project-tracker.css`, PatternFly's custom properties set from the
app's colors in `ProjectTracker.Web/src/theme/tokens.ts`), Inter's font files (with their license), and the wording
(`messages/messages_en.properties`: sentence case, **Create an account**). The page's header shows the realm's display
name: **Project Tracker** for the shared realm, an enterprise organization's name on its realm. Made for Keycloak 26.3.

- **Dark** follows the operating system: Keycloak sets PatternFly's dark class from it. The app's own Light / Dark /
  System choice cannot reach Keycloak's pages.
- **A change to the theme** shows on the next page load (`start-dev` does not cache themes). A change of colors in
  `tokens.ts` must be copied into the stylesheet: `src/theme/keycloakTheme.test.ts` fails until it is.
- **An existing Keycloak** needs the volume: `docker compose -f docker-compose.yml -f docker-compose.keycloak.yml up -d
  keycloak` recreates the container with it (the realm data stays). Then `.\scripts\dev-setup.ps1` selects the theme on
  every realm (a new volume gets it from `realm.json`).
- **Enterprise realms** the app creates get it from `GroundUp:Auth:EnterpriseLoginTheme` in
  `ProjectTracker.Api/appsettings.json` (GroundUp sets it on each new realm; empty means Keycloak's own look).

## A fresh environment

1. Stop the app, then run `.\scripts\dev-reset.ps1` from the repo root. It deletes the Postgres and Keycloak data, starts fresh containers (Keycloak imports the realm); the app applies the migrations when it starts.
2. Start the app (F5).
3. Run `.\scripts\dev-setup.ps1`. It runs the setup wizard with the dev values and creates the first admin (`robertsbeck1979+admin@gmail.com` / `Admin123!Admin`).
4. Restart the app. It starts with no Keycloak validation errors.

The first time on a new PC, step 1 also works (there is nothing to delete). Keycloak admin console: http://localhost:8080 (admin / admin).

## When the settings apply

Keycloak reads `realm.json` **only when it creates the realm**, on a new Keycloak volume. Changing the file, `.env` or the compose values does nothing to a realm that already exists. To apply a change, either:

- run `.\scripts\dev-reset.ps1` (deletes all dev data), or
- make the same change by hand in the admin console, for this environment only.

## Changing the defaults with `.env`

Copy `.env.example` to `.env` in `apps/ProjectTracker/` (gitignored) and set what you need, then reset.

- **Real email through Gmail:** turn on 2-Step Verification for the Google account, create an app password (Google Account → Security → App passwords), and set the `KC_SMTP_*` lines shown in `.env.example`. Gmail delivers `yourname+anything@gmail.com` to `yourname@gmail.com`, and Keycloak treats each plus-address as a different user, so test users need no extra accounts. Revoke the app password when you are done.
- **Console admin's email:** `dev-setup.ps1` gives the master `admin` user an email address so Realm settings → Email → Test connection works: `KC_ADMIN_EMAIL`, else `KC_SMTP_FROM`, else `admin@projecttracker.local`. It applies on every run, without a reset.
- **Require email verification:** `KC_VERIFY_EMAIL=true`. Users who registered while it was off are recorded as unverified and will be asked to verify at their next sign-in.

Keep `.env` out of the repository: it can hold a real mail password.

## `corp-idp`: a pretend company sign-in system

An enterprise organization (GU-69) signs its people in through its company's own sign-in system, such as Entra ID or Okta, which its first admin connects in the organization's realm. `corp-idp` plays that company in development and tests only. It is a Keycloak realm with a client the organization's realm connects to and a few employees. It never creates an organization or anything a customer has: those are made by signing up, as a customer would.

It comes from `corp-idp.json`, mounted next to `realm.json`. Keycloak imports a realm that does not exist yet on every start, so an existing environment gets it by recreating the Keycloak container, from `apps/ProjectTracker`: `docker compose -f docker-compose.yml -f docker-compose.keycloak.yml up -d keycloak` (no reset; a plain restart does not pick up the new file). Check: http://localhost:8080/realms/corp-idp answers.

**Connecting it** (TESTING.md Part 16 does this in an organization's realm console; the e2e tests through the admin API):

| Field | Value |
|---|---|
| Provider | OpenID Connect v1.0 |
| Discovery endpoint | `http://localhost:8080/realms/corp-idp/.well-known/openid-configuration` |
| Client authentication | Client secret sent as post |
| Client ID | `groundup-broker` |
| Client Secret | `corp-idp-dev-secret` (dev only) |

Its redirect URIs are `http://localhost:8080/realms/*`, so every dev realm may use it.

**Employees**, each enabled with a verified email and the password `Corp123!Corp`:

| Username | Name | Email | In TESTING.md Part 16 |
|---|---|---|---|
| `acme-admin` | Ada Admin | `robertsbeck1979+acme-admin@gmail.com` | the organization's first admin (her password account and her Corp account become one) |
| `ana` | Ana Employee | `robertsbeck1979+corp-ana@gmail.com` | joins at her first sign-in |
| `ben` | Ben Employee | `robertsbeck1979+corp-ben@gmail.com` | invited |
| `leo` | Leo Leaver | `robertsbeck1979+corp-leo@gmail.com` | not invited, then leaves |

The e2e tests make their own employees in `corp-idp` each run and delete them afterwards, so they never depend on these.

**The walkthrough's creator** is in the shared realm, not here: `scripts/dev-setup.ps1` creates Olive Owner (`robertsbeck1979+owner@gmail.com` / `Owner123!Owner`) with a verified email on every run, so she may create an enterprise organization from the Session page.

## What is still manual

Nothing in Keycloak. Outside it:

- **The hosts file**, for the subdomain tests only (API guide Part 12): add `127.0.0.1 my-test-org.projecttracker.test` and `127.0.0.1 second-org.projecttracker.test` to `C:\Windows\System32\drivers\etc\hosts` as Administrator.
- **A Gmail app password**, only if you want real email instead of Mailpit.

## Not for production

`realm.json`, `corp-idp.json` (a fixed client secret and passwords, and redirect URIs for every realm), the defaults in `docker-compose.keycloak.yml` and the dev values in `appsettings.Development.json` (master key, bootstrap token) are for local development: `admin` / `admin` for the Keycloak console, `start-dev`, plain HTTP and localhost URIs. A real deployment creates its own realm, keeps the master key and bootstrap token in a secret store, and runs the setup wizard with its own master login.
