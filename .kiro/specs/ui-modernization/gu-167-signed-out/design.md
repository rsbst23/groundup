# Design: signed out and first run (GU-167)

Requirements: `requirements.md` (decisions Q1 to Q12). Rules: `.kiro/steering/ui-design.md`. Everything is in Project
Tracker (`apps/ProjectTracker/`, `scripts/dev-setup.ps1`) except **one optional setting in GroundUp's Keycloak
realm creation** (Q1, section 2.3).

## 1. The parts and the four PRs

| Part | PR | Files |
|---|---|---|
| The theme: CSS, messages, fonts | 1 | `apps/ProjectTracker/keycloak/themes/project-tracker/login/` (new: `theme.properties`, `resources/css/project-tracker.css`, `resources/fonts/`, `messages/messages_en.properties`) |
| Using it in development | 1 | `apps/ProjectTracker/docker-compose.keycloak.yml` (a volume), `keycloak/realm.json` (`loginTheme`), `scripts/dev-setup.ps1` (sets it on an existing realm), `keycloak/keycloak.md` |
| The theme's contrast test | 1 | `ProjectTracker.Web/src/theme/keycloakTheme.test.ts` (new) |
| Enterprise realms (GroundUp) | 1 | `src/GroundUp.Auth.Services/Configuration/AuthOptions.cs` (G13), `src/GroundUp.Auth.Keycloak/KeycloakIdentityProviderProvisioner.cs`, `tests/GroundUp.Tests.Unit/Auth/Keycloak/EnterpriseRealmProvisioningTests.cs`, Project Tracker's `appsettings.json` |
| Which pages need a session; straight to Keycloak | 2 | `routing/requireSession.ts` (new), `routes/$org.tsx`, `routes/system.tsx`, `routes/session.tsx`, `routes/index.tsx` |
| `/sign-in` and the sign-in return | 2 | `routes/sign-in.tsx` (new), `features/signIn/SignInPage.tsx` (new), `features/session/returnTo.ts`, `features/session/landing.ts` (unchanged logic, new caller), `features/session/useSessionActions.ts` (the signed-out note) |
| Reserved address words | 2, 3 | `routing/pageWords.json`, `ProjectTracker.Api/ProjectTrackerAddresses.cs` (`sign-in`, `welcome`) |
| e2e helpers | 2, 3 | `e2e/support/app.ts` (`signIn`, `signUpWithOrganization`) |
| `/welcome` | 3 | `routes/welcome.tsx` (new), `features/welcome/WelcomePage.tsx` (new, from `CreateOrganizationForm` and `CreateEnterprisePanel`), `shell/OrganizationSwitcher.tsx` |
| Profile and sessions | 3 | `routes/session.tsx`, `features/session/components/*` (organizations and create parts leave) |
| Invitation and join pages | 4 | `features/acceptance/AcceptancePage.tsx` and its parts, `features/signIn/CenteredPage.tsx` (the shared small layout) |

## 2. The Keycloak theme (PR 1)

### 2.1 The theme

```
keycloak/themes/project-tracker/login/
  theme.properties                 parent=keycloak.v2, import=common/keycloak, styles=css/project-tracker.css (after the parent's)
  messages/messages_en.properties  doRegister=Create an account, registerTitle=Create an account,
                                   loginAccountTitle=Sign in to {0} (the realm's display name)
  resources/css/project-tracker.css
  resources/fonts/inter-latin-*.woff2 (from @fontsource-variable/inter, SIL Open Font License, its LICENSE copied)
```

- `keycloak.v2` is Keycloak 26's PatternFly 5 login theme. The stylesheet sets PatternFly's custom properties
  (`--pf-v5-global--primary-color--100`, `--pf-v5-global--BackgroundColor--100`, `--pf-v5-global--Color--100`,
  `--pf-v5-global--BorderColor--100`, `--pf-v5-global--FontFamily--text`, `--pf-v5-global--BorderRadius--sm`, …) from
  option A's tokens: `:root` for light, `.pf-v5-theme-dark` for dark (the class Keycloak sets from the operating
  system, gap G1).
- The values are copied from `src/theme/tokens.ts` with a comment naming each token; the contrast test (2.4) reads them
  back, so a drift between the two is caught.
- No template (`.ftl`) is copied: upgrades of Keycloak keep working, and the pages keep Keycloak's own accessibility.
- The page's card and the product name at the top use the theme's surface and type; nothing else changes layout.

### 2.2 Development

- `docker-compose.keycloak.yml`: `./keycloak/themes/project-tracker:/opt/keycloak/themes/project-tracker:ro`. `start-dev`
  turns the theme cache off, so a change shows on the next page load.
- `realm.json`: `"loginTheme": "project-tracker"` (a new volume gets it).
- `scripts/dev-setup.ps1`: a step `Set-KeycloakLoginTheme`, as `Set-KeycloakAdminEmail`: the master token, then
  `PUT /admin/realms/project-tracker` with `{ "loginTheme": "project-tracker" }` only (a partial update; nothing else is
  sent), and the same for every enterprise realm the shared database lists, so existing dev realms get it (Q11).
- `keycloak.md`: where the theme is, how to see a change, and that Keycloak follows the operating system's scheme.

### 2.3 Enterprise realms (GroundUp, Q1)

- `AuthOptions` gets `EnterpriseLoginTheme` (bound from `GroundUp:Auth:EnterpriseLoginTheme`; `KeycloakOptions` comes
  from the settings database, not configuration, gap G13).
- `KeycloakIdentityProviderProvisioner.BuildRealm(spec, smtpServer)` becomes `BuildRealm(spec, smtpServer, loginTheme)`;
  when `loginTheme` is not blank the realm JSON gets `["loginTheme"] = loginTheme`, else nothing changes. The caller
  passes `AuthOptions.EnterpriseLoginTheme`.
- Unit tests in `EnterpriseRealmProvisioningTests`: with a theme the realm carries it; without one (null, empty,
  whitespace) it has no `loginTheme`.
- Project Tracker's `appsettings.json` sets it to `project-tracker`.
- An integration test in `KeycloakProvisionerTests` (a real Keycloak): a realm created with a theme uses it, one
  without uses Keycloak's own.

### 2.4 The contrast test

`src/theme/keycloakTheme.test.ts` reads `keycloak/themes/project-tracker/login/resources/css/project-tracker.css`, takes
each `--pf-v5-global-*` value of the light and the dark block, checks they equal the token they name in a comment, and
checks the pairs (text on background, link on background, primary button text on primary, border on background) with
`contrast()` at 4.5:1 for text and 3:1 for edges.

## 3. Which pages need a session (PR 2)

`routing/requireSession.ts`:

```ts
export async function requireSession(queryClient: QueryClient, location: ParsedLocation): Promise<MeDto>
```

- Reads the session (`sessionQueryOptions`, as the root does). Signed in: returns it.
- Signed out: `throw redirect({ to: '/sign-in', search: { next: location.href, go: true } })`. `/sign-in` with `go`
  starts the sign-in at once (section 4), so the person lands on Keycloak's page without seeing ours.
- Called from the `beforeLoad` of `/$org` (every organization and project page), `/system`, `/session`, `/welcome`.
  Pages that need no session do not call it: `/sign-in`, `/invite/$token`, `/join/$token`, `/wizard`, `/diagnostics`,
  `/mailbox` (Requirement 2.3).
- The root (`routes/index.tsx`): signed out → `requireSession`'s redirect, except after a sign-out (section 5); signed in
  with nowhere to be (no organization) → `/welcome` (it was `/session`).
- An organization's own address: `/sign-in` sees the host's organization (`useHostSignIn`, as `SignedOutPanel` does
  today) and starts its company sign-in instead (Q7).

## 4. `/sign-in` (PR 2)

`routes/sign-in.tsx`, `validateSearch`: the outcome the API adds after a sign-in (`result`, `alreadyMember`, `error`,
`idpError`, `next`, today's `sessionSearchSchema`) plus `go` (true) and `signedOut` (true).

`SignInPage` (in `CenteredPage`, a small centered card with the product name, no sidebar, both schemes):

| State | What it does |
|---|---|
| A sign-in's outcome (`result`/`error` in the address) | Today's `/session` landing, moved: `landingAction(outcome)` opens the picker or goes on to `next` (or `/`); an `error` shows its `CallbackOutcome` message with **Sign in** and **Try a different account**, and does not go on. The outcome is then removed from the address. |
| `go` and not signed in, no error | Starts the sign-in at once (`useStartSignIn` `{ kind: 'login' }`, or the host's company sign-in), returning to `/sign-in?next=…`. A "Taking you to the sign-in…" line shows meanwhile. |
| `signedOut`, or opened by its address | "You are signed out." with **Sign in** (contained), **Sign in with a different account** (outlined, `forceLogin`), and the small link **Sign in and ask for my password** (`passwordSignIn`, Requirement 3.2). |
| Signed in, nothing to land | Goes to `/`. |

`returnTo.ts`: `buildReturnUrl` returns `/sign-in` (was `/session`), and `pageToReturnTo` skips `/sign-in` as it skipped
`/session`, so `next` is the page the person asked for. The API takes any path on the site as the return address
(`AuthController`), so nothing changes there.

**No loop:** `go` is dropped from the address before starting (the return address never carries it), and a return with
an `error` never starts a sign-in by itself (Requirement 2.5).

## 5. After a sign-out (PR 2)

GroundUp's `AuthController` sends Keycloak's sign-out back to the site's root (`post_logout_redirect_uri` = `/`), which
would now go straight to Keycloak again. Without a GroundUp change:

- `useSessionActions().signOut` and `signOutEverywhere` write a note before leaving for Keycloak:
  `sessionStorage['pt-signed-out'] = '1'` (this tab only).
- The root, signed out, reads it: present → remove it and redirect to `/sign-in?signedOut=true`; absent → section 3.
- So a sign-out shows "You are signed out." (Requirement 3.4), and opening the site later goes to Keycloak as Jira does.
  A sign-out in another tab is not noted in this one; that tab goes to Keycloak's page, which is also right.

## 6. Create an account (PR 2)

- Keycloak's Register page is reached from its sign-in page (**Create an account**, 2.1). The app's sign-up form and its
  organization name go (`SignedOutPanel`'s sign-up part, `useStartSignIn`'s `signup` kind stays unused by the app and is
  removed with it; the API's sign-up endpoint stays, as GroundUp's).
- A new account signs in and returns to `/sign-in` → `/` → `/welcome` (no organization).
- e2e `signUpWithOrganization(person, organization)`: `ensureKeycloakUser` (as today: the account is made through
  Keycloak's admin API, verified), `page.goto('/sign-in')`, **Sign in and ask for my password**, `signInOnKeycloak`, then
  on `/welcome` fill **Name** and **Create organization**, then `goHome` and `expectWhere` as today. `signIn(person)`:
  `page.goto('/sign-in')` and the same button. Their callers do not change.
- One e2e test opens Keycloak's Register page from the sign-in page and checks its title and look (it does not register:
  email verification would need Mailpit; the admin API path is what every other test uses).

## 7. `/welcome` (PR 3)

`routes/welcome.tsx` (`requireSession`), `WelcomePage` in `CenteredPage`:

- `h1` **Create your organization**.
- **Your organizations** (when `myTenants` has any): a list of links to each For you (as `OrganizationsPanel` lists
  them), above the form, as Atlassian steers people back to their sites.
- The form: **Name** (`TextField`), the address preview `/{slug}` (the API's slug rule, `slugOf` in the e2e, mirrored in
  a small pure `organizationSlug(name)` with Vitest), **Create organization** (contained). On success it opens the new
  organization's For you; field errors under the field (`fieldErrorsFor`).
- **Create an enterprise organization** when `useEnterpriseCreation` allows it (today's `CreateEnterprisePanel`,
  moved), unchanged in behavior.
- **Waiting for an invitation?** "Ask your administrator to invite {email}. The invitation's email brings you back."
- The switcher's **Create an organization** goes to `/welcome` (was `/session`).

## 8. Profile and sessions (PR 3)

`routes/session.tsx` keeps the settings layout (Personal settings, GU-166) and shows:

- **Profile:** `ProfileDetails` (name, email, the tab's scope and the default scope, as today). No **Change your
  password** link (gap G2).
- **Sessions:** `SignOutPanel` as today (**Sign out**, **Sign out everywhere**).
- Gone: `SignedOutPanel` (moved to `/sign-in`), the landing (moved), `OrganizationsPanel` and `CreateOrganizationForm`
  and `CreateEnterprisePanel` (moved to `/welcome`).

## 9. Invitation and join pages (PR 4)

`AcceptancePage` renders in `CenteredPage`; its content, its states and its buttons' names stay. Its **Sign in** and
**Create an account** go through `useStartSignIn` returning to the invitation's address, as today.

## 10. Tests

- Vitest (PR 2): `requireSession` (signed in, signed out → `/sign-in?next&go`), `buildReturnUrl` and `pageToReturnTo`
  with `/sign-in`, the root's choice (signed-out note, no organization → `/welcome`), the `SignInPage` state table as a
  pure function (`signInState(search, signedIn)`), the signed-out note.
- Vitest (PR 1): section 2.4. (PR 3): `organizationSlug`.
- .NET (PR 1): section 2.3.
- e2e: a new `e2e/sign-in.spec.ts` (PR 2: signed out an organization page goes to Keycloak and back to it; a sign-out
  shows "You are signed out." and stays there; an `error` return shows its message and does not loop; Keycloak's sign-in
  and Register pages in our look; an enterprise organization's own address goes to its company sign-in) and
  `e2e/welcome.spec.ts` (PR 3: a new person lands on `/welcome`, creates the organization; a member of an organization
  sees it listed there; Profile and sessions); the invitation spec checks the new look (PR 4). Every other spec runs
  unchanged through the helpers.

## 11. Risks and open points

| Risk | What we do |
|---|---|
| A redirect loop (Keycloak ↔ `/sign-in`) | `go` never goes into the return address; an `error` return never starts a sign-in; an e2e checks a refused sign-in. |
| A sign-out signs straight back in (Keycloak still has a session elsewhere) | The signed-out note stops the automatic start (section 5). |
| The e2e helpers break every spec | They change in one place; the full e2e runs in PR 2 and PR 3. |
| PatternFly's custom property names change in a Keycloak upgrade | The theme only sets properties (no templates); `keycloak.md` names the Keycloak version it was made for; the screenshot e2e shows a break. |
| Inter in Keycloak | The font files are copied into the theme with their license; no CDN. |
| **Change your password**'s address | Left out (gap G2). |
| `sign-in` and `welcome` become reserved slugs | Added to both word lists (the test that they agree passes); an existing organization with that slug in a dev database is not expected. |

## 12. Gap analysis (before the tasks)

| # | Gap | Resolution |
|---|---|---|
| G1 | `keycloak.v2` (checked in the 26.3.5 image) loads `css/styles.css` and PatternFly 5 as `stylesCommon`, and switches dark mode with the class `pf-v5-theme-dark` (`darkMode=true`), set by its script from the operating system. A child theme's `styles` replaces the parent's list. | `theme.properties`: `styles=css/styles.css css/project-tracker.css` (the parent's first). The dark values go under `.pf-v5-theme-dark` (not a media query), so they follow exactly what Keycloak shows. |
| G2 | **Change your password:** no API call gives the web app Keycloak's address or the session's realm (`/auth/host`, `/auth/me` do not), and an enterprise organization's realm differs from the shared one. A link needs a GroundUp change (or a new Project Tracker endpoint that knows each realm). | Left out of this story (YAGNI): Keycloak's sign-in page already has **Forgot password**. Requirement 6.1 says so. A follow-up story can add it if Rob wants it. |
| G3 | `SignedOutPanel` is also used by `RequireTenant` and the Mailbox page. | It goes with `/session`'s signed-out part; both show a small `SignInPrompt` (a sentence and **Sign in**, to `/sign-in?go`) instead. `RequireTenant`'s signed-out branch is rare now (its pages need a session). |
| G4 | The e2e use `/session` beyond the helpers: `addresses.spec.ts` (an organization's own host, 1 place), `enterprise.spec.ts` (an enterprise organization's host sign-in, 5 places), `settings-areas.spec.ts` and `shell.spec.ts` (Profile and sessions opens `/session`: unchanged). `landed()` waits for `/session`. | `landed()` waits until the address is no longer `/sign-in`. The host specs go to `/sign-in` (signed out) instead of `/session`; their button names stay. The two Profile checks stay as they are. So the spec changes are the helpers plus `addresses.spec.ts` and `enterprise.spec.ts`, more than "one place". |
| G5 | `/system`'s `beforeLoad` resolves System through the API; signed out it shows its address error. | `requireSession` runs first there too. |
| G6 | `dev-setup.ps1` would need the enterprise realms' names. | It lists the realms from Keycloak (`GET /admin/realms`) and sets the theme on every realm but `master`, a partial update of `loginTheme` only. |
| G7 | The root on an organization's own host asks the host only when signed in. | Signed out on such a host it goes to `/sign-in?go`, which starts the company sign-in (`useHostSignIn`). |
| G8 | `TESTING.md` mentions the Session page 21 times as the sign-in and create page. | Updated in PR 2 (signing in) and PR 3 (`/welcome`, Profile and sessions). |
| G9 | `sign-in` and `welcome` must become reserved slugs, in both word lists. | PR 2 adds `sign-in`, PR 3 `welcome`, with the API list (the test that they agree runs in each). |
| G10 | `BUILD_PHASES.md` lists GU-167 with an empty status. | Updated when the story is done. |
| G11 | PatternFly's dark theme gives the card, the primary button and the fields literal colors, and its login header redefines the text color as light (for Keycloak's picture behind it). | The sheet sets those components' own properties from ours (`.login-pf .pf-v5-c-…`) and the header through `--pt-header-color`; the contrast test checks them. |
| G12 | Keycloak's pages break on the browser's Back (`Invalid Request`); the theme's `Back to sign in` replaces `Back to Login`, which `signInOnKeycloak` clicked. | The helper accepts both. `corp-idp` (the pretend company) keeps Keycloak's own look: `dev-setup.ps1` skips it. |
| G13 | `KeycloakOptions` is filled from the settings database (`KeycloakOptionsSetup`), so a configuration key there would need a setting definition and the setup wizard. | The setting is `AuthOptions.EnterpriseLoginTheme` (`GroundUp:Auth`, already bound from configuration). GroundUp's real-Keycloak integration suite has a test: a realm made with the theme uses it, one without uses Keycloak's own. |
| G14 | System's pages signed in through `system=true` (a System Admin's sign-in, GU-117) from their address error; going straight to Keycloak skips that page. | `requireSession(..., { system: true })` on `/system` adds `system=true` to `/sign-in?go`, which passes it to the sign-in. |
| G15 | **Sign in with a different account** and **Sign in and ask for my password** both make Keycloak ask (`forceLogin`); `passwordSignIn` is the enterprise host's realm page instead of the company's. | Both buttons use `forceLogin` (the second is kept for development and the tests, Requirement 3.2); on a host that signs in through the company, **Sign in with a password account** (`passwordSignIn`) is there too, as on the old Session page. |
| G16 | The root shell and the centered pages were chosen from the address, which changes before the page does: during a sign-in's navigation the two layouts swapped under a page still showing, and it could stay on "Signing you in…". | The root chooses from the rendered route (`useMatches`), not the address. |
| G17 | A sign-in with organizations to choose and no page to return to opened the picker, but the root now goes to `/welcome`, which has no shell (the picker is in the shell). | `landingAction` opens the picker only when there is a page to return to; otherwise `/welcome` lists the organizations, as Atlassian's start page. |
| G18 | `OrganizationsPanel` was to leave Profile and sessions, but it is the only place to **Leave** an organization (and **Switch** one that is not the default). | It stays on Profile and sessions (no create form); `/welcome` lists the organizations as links. |
| G19 | Every e2e that created an organization from the Session page (`scope-per-tab.spec.ts` 8.5, `enterprise.spec.ts` 16B.1, `addresses.spec.ts`) needed a new start. | They open `/welcome`; creating there also opens the new organization. |
