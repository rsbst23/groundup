# Tasks: signed out and first run (GU-167)

Requirements (Q1 to Q12) and design approved (2026-12-24). One numbered task at a time, then stop for Rob's review.
Four PRs, not stacked (Q12): part 1 on `ui/gu-167-signed-out` (with this spec); after each merge the next part starts
on a fresh branch from `main`: `ui/gu-167-sign-in`, `ui/gu-167-welcome`, `ui/gu-167-acceptance`. Everything is in
Project Tracker and `scripts/`, except design 2.3 (one optional GroundUp setting).

**Gap analysis:** design section 12 (G1 to G10), applied below. Also:
- No npm package is added; Inter's font files are copied from the installed `@fontsource-variable/inter`.
- The Keycloak container must be recreated (`docker compose ... up -d keycloak`) to pick up the new volume (task 1),
  and the API restarted to read the new setting; stop the API before a .NET build.
- The demo scripts are not kept working now (GU-171).

## Part 1: the Keycloak theme

- [x] 1. The theme in development
  - [x] 1.1 `keycloak/themes/project-tracker/login/`: `theme.properties` (G1), `css/project-tracker.css` (light and
        `.pf-v5-theme-dark`, values from `tokens.ts` with the token named), Inter's latin font files and license,
        `messages_en.properties` (Create an account, Sign in to {realm})
  - [x] 1.2 The volume in `docker-compose.keycloak.yml`, `loginTheme` in `realm.json`, `Set-KeycloakLoginTheme` in
        `scripts/dev-setup.ps1` (every realm but master, G6), `keycloak.md`
  - [x] 1.3 `src/theme/keycloakTheme.test.ts` (design 2.4)
  - [x] 1.4 Recreate Keycloak, run the setup step; screenshots of Keycloak's sign-in, register, forgot password and an
        error page in both schemes and on a phone; the full e2e (sign-in still works)

- [x] 2. Enterprise realms (GroundUp) and the end of part 1
  - [x] 2.1 `AuthOptions.EnterpriseLoginTheme` (G13); `BuildRealm` adds `loginTheme` when set (design 2.3); unit tests
  - [x] 2.2 Project Tracker's `appsettings.json` sets it
  - [x] 2.3 `dotnet build`; `dotnet test` for `GroundUp.Tests.Unit`, `GroundUp.Tests.Integration` and both Project Tracker
        test projects; web checks; the full e2e (an enterprise organization's company sign-in in our look: screenshot)

## Part 2: straight to Keycloak and `/sign-in`

- [x] 3. The pure parts
  - [x] 3.1 `requireSession` (design 3), the signed-out note (design 5), `signInState(search, signedIn)` (design 4),
        `buildReturnUrl` and `pageToReturnTo` with `/sign-in`; Vitest for each
  - [x] 3.2 `sign-in` in both reserved word lists (G9)
  - [x] 3.3 `tsc`, `eslint`, Vitest green

- [x] 4. `/sign-in`, the routes and the helpers
  - [x] 4.1 `CenteredPage`, `SignInPage`, `routes/sign-in.tsx`; the landing moves from `/session`
  - [x] 4.2 `requireSession` in `/$org`, `/system` (G5), `/session`; the root (signed-out note, own host G7, no
        organization still `/session` until part 3)
  - [x] 4.3 `SignInPrompt` for `RequireTenant` and the Mailbox page (G3); the app's sign-up form goes (design 6)
  - [x] 4.4 e2e helpers (`signIn`, `signUpWithOrganization` still through the old create form until part 3, `landed`,
        G4), `addresses.spec.ts`, `enterprise.spec.ts`
  - [x] 4.5 `e2e/sign-in.spec.ts` (design 10, PR 2 part); `TESTING.md` (G8), `e2e/README.md`
  - [x] 4.6 All suites green; screenshots of `/sign-in` (signed out, an error) in both schemes and on a phone

## Part 3: `/welcome` and Profile and sessions

- [x] 5. `/welcome`
  - [x] 5.1 `organizationSlug` and its Vitest; `welcome` in both word lists (G9)
  - [x] 5.2 `WelcomePage`, `routes/welcome.tsx` (design 7); the root sends a person with no organization there; the
        switcher's Create an organization
  - [x] 5.3 `signUpWithOrganization` creates the organization on `/welcome`
  - [x] 5.4 All suites green (screenshots with task 6.3)

- [x] 6. Profile and sessions, e2e and docs
  - [x] 6.1 `/session` as Profile and sessions (design 8); the parts that moved are removed
  - [x] 6.2 `e2e/welcome.spec.ts` (design 10, PR 3 part); `TESTING.md`, `e2e/README.md`
  - [x] 6.3 All suites green; screenshots of `/welcome` and Profile and sessions in both schemes and on a phone

## Part 4: the invitation and join pages

- [ ] 7. The new look and the end of the story
  - [ ] 7.1 `AcceptancePage` in `CenteredPage` (design 9); the states and button names unchanged
  - [ ] 7.2 The invitation e2e checks the look; `TESTING.md`; `BUILD_PHASES.md` (G10)
  - [ ] 7.3 All suites green; screenshots; Jira: GU-167 comment; the PR
