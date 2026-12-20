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

## A fresh environment

1. Stop the app, then run `.\scripts\dev-reset.ps1` from the repo root. It deletes the Postgres and Keycloak data, starts fresh containers (Keycloak imports the realm) and applies the migrations.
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

## What is still manual

Nothing in Keycloak. Outside it:

- **The hosts file**, for the subdomain tests only (API guide Part 12): add `127.0.0.1 my-test-org.projecttracker.test` and `127.0.0.1 second-org.projecttracker.test` to `C:\Windows\System32\drivers\etc\hosts` as Administrator.
- **A Gmail app password**, only if you want real email instead of Mailpit.

## Not for production

`realm.json`, the defaults in `docker-compose.keycloak.yml` and the dev values in `appsettings.Development.json` (master key, bootstrap token) are for local development: `admin` / `admin` for the Keycloak console, `start-dev`, plain HTTP and localhost URIs. A real deployment creates its own realm, keeps the master key and bootstrap token in a secret store, and runs the setup wizard with its own master login.
