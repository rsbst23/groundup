# End-to-end tests (Playwright)

A real browser (Chromium) clicks through the sample web app against the running dev stack. Each spec scripts a part of [TESTING.md](../TESTING.md); the manual stays the readable version of the same steps.

| Spec | TESTING.md |
|---|---|
| `scoped-access.spec.ts` | Part 7: Scoped access (GU-105) |
| `scope-per-tab.spec.ts` | Part 8: Each tab in its own scope (GU-112) |
| `settings.spec.ts` | Part 9: Settings (GU-91) |
| `implicit-access.spec.ts` | Part 10: Implicit access (GU-116), a short version |
| `projects.spec.ts` | Part 13: Projects (GU-113): the first project, the sidebar and list, refusals, a member without the key |
| `issues.spec.ts` | Part 14: Issues (GU-92): create from the list and the top bar, the section and the full page, a field error, a new project key, a viewer and a member, delete |
| `permission-keys.spec.ts` | Part 12: Permission keys and the policy editor (GU-118, GU-110) |
| `addresses.spec.ts` | Part 11: Addresses and the shell (GU-117), with the organization `E2E Host` on `e2e-host.localhost:5173` |
| `enterprise.spec.ts` | Part 16: Enterprise organizations (GU-69 part 1): create one with its realm, the first admin's invitation on its host, Resend, Revoke and Invite, a taken slug |
| `sign-in-keys.spec.ts` | Part 17: Sign-in keys (GU-143): Rotate now, with and without removing the old key at once, a key in the wrong format, importing a key, back to a generated key, a new provisioning key through the repair; a fresh sign-in after each. The specs after it sign in with the rotated keys |
| `object-security.spec.ts` | Part 20: Object-level security (GU-40): areas, grants inherited down the tree, an admin without a grant, a viewer before and after a grant, the assignee picker, the Area filter |
| `theme.spec.ts` | The theme (GU-164): Light, Dark and System, kept after a reload |
| `shell.spec.ts` | The app shell (GU-165): the switcher, the account menu, the developer tools, the sidebar and the project header |
| `quick-search.spec.ts` | Quick search (GU-169): the top bar's search, opened by a click, `/` and Ctrl K (a `/` typed in a field is typed, none while another dialog is open); recent projects and common pages before typing; projects by name and key and the pages a person may open; the arrow keys, Enter and Escape; Enter with nothing found (a project's issues, else the Search results page); the Projects page's `?q=`; the phone's icon and Close search; no search on System pages; issues by key, number and title, none from a project the person may not open or from another organization, View all after 5 and the Search results page, a new issue found |
| `recent-starred.spec.ts` | Recent and Starred (GU-122). Starred: star from a project's header, the sidebar's ••• and the Projects page; starred projects first in the sidebar; the Starred page oldest first, Remove star; a project closed to a member or deleted leaves the list. Recent: opening issues fills the Recent page newest first, with when; quick search shows them before typing; Clear recent empties the page, the sidebar and quick search |
| `settings-areas.spec.ts` | The settings areas (GU-166): Organization settings, Project settings, System administration and Personal settings; only the pages a person may open; collapsed and on a phone; the developer tools' Session tab |
| `sign-in.spec.ts` | Signed out (GU-167): a page that needs a session goes straight to Keycloak and back to it, a sign-out says "You are signed out." and stays, a refused sign-in shows why and does not start another, Keycloak's sign-in and Register pages in our look |
| `welcome.spec.ts` | Create your organization (GU-167): a new person lands on `/welcome` and creates the organization there; someone in organizations sees them listed first; Profile and sessions has no create form |

## Running them

1. The dev stack, set up once after a reset (see TESTING.md, Before You Start):
   ```powershell
   .\scripts\dev-reset.ps1 -Force     # only for a fresh environment
   # start the API (F5, or: dotnet run --project apps/ProjectTracker/ProjectTracker.Api --urls http://localhost:5000)
   .\scripts\dev-setup.ps1            # then restart the API
   ```
2. The web app's dev server, in `apps/ProjectTracker/ProjectTracker.Web`: `npm run dev` (http://localhost:5173).
3. The browser, once per machine: `npx playwright install chromium`.
4. The tests, in `apps/ProjectTracker/ProjectTracker.Web`:
   ```powershell
   npm run e2e            # all specs, headless
   $env:E2E_SLOW_MO=600; npx playwright test --headed   # watch it work: a visible browser, 600 ms between actions
   npx playwright test --headed --debug   # watch and step through
   npm run e2e:report     # the last run's report, with screenshots of failures
   npm run e2e -- --trace retain-on-failure   # also record traces (slower: a long run can time out)
   ```

The tests start no servers. Every run creates new people and organizations named with the run's id (`e2e-alice-251208153012@example.com`, `E2E Org 251208153012`), so runs need no reset in between and do not collide; a reset clears them. The exception is an enterprise organization, which has its own Keycloak realm and counts toward `auth.enterprise.max-organizations`: `enterprise.spec.ts` deletes its realm (Keycloak admin API) and soft-deletes its organization (`support/devDatabase.ts`, `docker exec` into the dev Postgres, until offboarding, GU-126, exists) when it ends.

## No email is sent

The dev `.env` may point Keycloak at a real SMTP server (for example Gmail), and Keycloak verifies email addresses on sign-up. So the tests never register through Keycloak's form: they create each account through Keycloak's admin API with the email already verified (`support/keycloakAdmin.ts`, the master login `admin` / `admin`), then sign in. Invitations go to the sample API's development mailbox (`/api/dev/invitation-emails`), not to SMTP.

## Writing a spec

- One `test.describe.serial` per TESTING.md part: the steps share people and run in order.
- `support/app.ts` has the helpers: a browser per person (`openBrowser`; a second tab is `person.context.newPage()`, signed in too), founding an organization (`signUpWithOrganization`: a sign-in, then Create organization on `/welcome`), a sign-in from the sign-in page (`signIn`, then `landed` waits until the tab is past the sign-in page and the root, GU-167), an organization's address (`organizationPath`), a scope from the sidebar, the organization switcher or the Projects page's search (`enterScope`, `searchAndEnterScope`), a project (`createProject`, returning its address), a role, an invitation accepted, a page through its settings area (`openArea`: the gear's Organization settings, or a project's Project actions › Project settings, then the page in the area's menu, GU-166), quick search (`searchControl`, `searchPanel`, `openSearch`, GU-169), and where the tab is (`expectWhere`: the switcher, and the project's breadcrumb or, on its settings pages, the Project settings menu).
- Find elements by role and accessible name (`getByRole`, `getByLabel`), as a person would; avoid CSS classes except for MUI parts with no role (a chip's delete icon).
- Settings: `E2E_BASE_URL`, `E2E_KEYCLOAK_URL`, `E2E_KEYCLOAK_REALM`, `E2E_KEYCLOAK_ADMIN`, `E2E_KEYCLOAK_ADMIN_PASSWORD`, and for the cleanup `E2E_POSTGRES_CONTAINER`, `E2E_POSTGRES_USER`, `E2E_POSTGRES_DB`.
