# Requirements: signed out and first run (GU-167)

The sixth story of the UI modernization (GU-163, `../README.md`; the rules in `.kiro/steering/ui-design.md`). It does the
pages before someone is in an organization as Jira does: signed out, straight to the identity provider's sign-in
(Keycloak, in our look), as Jira sends people to Atlassian's login; the account first, then the organization. The pages'
content (GU-168) comes after.

**Today** (after GU-165, GU-166, GU-169 and GU-122):
- **Signed out:** the root (`routes/index.tsx`) sends a person with no session to `/session`, which shows
  `SignedOutPanel`: **Sign in**, **Sign in with a different account**, **Sign in and ask for my password**, an
  organization's own address's company sign-in (`useHostSignIn`), and **Sign up** with an organization name
  (**Sign up and create it**). Nothing goes straight to Keycloak.
- **`/session` does four jobs:** where every sign-in returns (`buildReturnUrl` always returns `/session`; the API adds
  `result`, `error`, `idpError`, `next`, handled by `landingAction` and `CallbackOutcome`, which can open the organization
  picker); Profile (`ProfileDetails`); your organizations (`OrganizationsPanel`); Create an organization
  (`CreateOrganizationForm`, `CreateEnterprisePanel`); and Sign out (`SignOutPanel`).
- **Sign-out:** the API ends the Keycloak session and Keycloak returns to the site's root (`/`, built in GroundUp's
  `AuthController`); the realm allows the root of each dev address as a post-logout address.
- **The e2e helpers** (`e2e/support/app.ts`) sign up with **Sign up and create it** and sign in with **Sign in and ask
  for my password**; every spec goes through them.
- **Keycloak:** 26.3, its default look; the shared realm comes from `apps/ProjectTracker/keycloak/realm.json` (imported
  only when the realm is created); enterprise realms are created by GroundUp's auth module (`CreateRealmRequest`).
- **Jira:** signed out, every page goes to Atlassian's login; you make an account first and create a site after;
  Atlassian steers people who already belong to a site back to it rather than into a new one
  ([CLOUD-12193](https://jira.atlassian.com/browse/CLOUD-12193)).

## Decisions (backlog review with Rob, 2026-12-24; the rule: when in doubt, do what Jira does)

| # | Decision |
|---|---|
| Q1 | **One small GroundUp change:** an optional login-theme setting for the enterprise realms GroundUp creates, which Project Tracker fills in. Everything else is in Project Tracker. |
| Q2 | **A CSS-only Keycloak login theme** on top of `keycloak.v2` (no copied templates), our colors and Inter, mounted with a docker volume; dark follows the operating system. |
| Q3 | **Signed out, straight to Keycloak's sign-in** from the root and every page that needs a session. `/sign-in` shows only after a sign-out and after a sign-in error. |
| Q4 | **The account first:** Keycloak's Register page, then the organization in the app; no organization name before sign-up. `signUpWithOrganization` keeps its name. |
| Q5 | **`/welcome`** after a sign-in with no organization: create a standard organization (or an enterprise one when allowed), or wait for an invitation; your organizations first if you have any. The switcher's **Create an organization** opens the same form. |
| Q6 | **`/session` is Profile and sessions** (address kept): Profile, a link to change the password, Sign out of this app, Sign out everywhere. The organizations and Create organization leave it; the sign-in return moves to `/sign-in`. |
| Q7 | **An organization's own address:** signed out, straight to the company's sign-in, as today. |
| Q8 | **Invitation and join pages:** restyled only. |
| Q9 | **The organization picker** after sign-in stays as it is (GU-168 restyles dialogs). |
| Q10 | **The login theme only:** sign in, register, verify email, forgot and update password, errors, account linking. Not the account console or the emails. |
| Q11 | **`scripts/dev-setup.ps1`** sets the theme on the existing `project-tracker` realm. |
| Q12 | **Four PRs, one after another (not stacked):** (1) the theme and the GroundUp setting; (2) straight to Keycloak, `/sign-in`, the sign-in return, the e2e helpers; (3) `/welcome`, Profile and sessions; (4) the invitation and join pages. |

## Requirements

### Requirement 1: The Keycloak login theme (PR 1)

1. A login theme named `project-tracker`, extending `keycloak.v2`, with only a stylesheet and messages (no copied
   templates): option A's colors (from `src/theme/tokens.ts`, written once into the theme's CSS), Inter, the radius and
   control heights of the app; in light and dark, following the operating system (`prefers-color-scheme`).
2. It covers every page of the login theme: sign in, register, verify email, forgot password, update password, error
   and info pages, and the account-linking pages of an enterprise organization's company sign-in.
3. The register link and title say **Create an account**; the sign-in title says **Sign in to Project Tracker**, or
   **Sign in to {organization}** on an enterprise realm (the realm's display name).
4. Contrast: every text and control pair passes WCAG AA in both schemes (the same values as `theme.test.ts`; a test
   reads the CSS and checks its pairs).
5. **Development:** the theme folder `apps/ProjectTracker/keycloak/themes/project-tracker/` is mounted into the Keycloak
   container (`docker-compose.keycloak.yml`); `realm.json` sets `loginTheme`; `scripts/dev-setup.ps1` sets it on an
   existing `project-tracker` realm (Q11) without touching anything else. `keycloak.md` says how.
6. **Enterprise realms (GroundUp, Q1):** GroundUp's realm creation takes an optional login theme from configuration
   (for example `GroundUp:Auth:Keycloak:LoginTheme`); when set, every new enterprise realm uses it; when not set,
   nothing changes. Project Tracker sets it to `project-tracker`. Unit tests (the realm request carries it, or not) and an
   integration test (a created realm has it).
7. Keycloak's own pages cannot read the app's stored Light/Dark/System choice; they follow the operating system. This is
   said in `keycloak.md` and `TESTING.md`.

### Requirement 2: Signed out, straight to Keycloak (PR 2)

1. With no session, the root and every page that needs one (an organization's pages, System's, Profile and sessions,
   `/welcome`) go straight to Keycloak's sign-in, and return to the page asked for after it (as Jira).
2. On an organization's own address (an enterprise organization's host), they go to its company sign-in (Q7).
3. The pages that need no session stay open signed out: `/sign-in`, the invitation and join pages (`/invite/{token}`,
   `/join/{token}`), and the development pages (setup, diagnostics, mailbox).
4. A page that cannot reach the API shows the error panel as today, never a loop of redirects.
5. A sign-in that Keycloak refuses or cancels comes back to `/sign-in` with the reason (Requirement 3.3), never to
   Keycloak again by itself.

### Requirement 3: The `/sign-in` page (PR 2)

1. A small centered page in the app's look (no sidebar), shown only for what Keycloak cannot show:
   - **After a sign-out:** "You are signed out." with **Sign in** and **Sign in with a different account**.
   - **After a sign-in error:** the error's message (today's `CallbackOutcome` texts) with **Sign in** and **Try a
     different account**.
   - **Opened by its address:** the same as after a sign-out.
2. It keeps **Sign in and ask for my password** (development and tests; the e2e helpers use it), as a small link.
3. **Every sign-in returns here** (`buildReturnUrl`), and the page does what `/session` does today: it reads the
   outcome, opens the organization picker when the API says so, and goes on to the page asked for (`next`), or to the
   root. It then removes the outcome from the address.
4. After a sign-out, the app shows this page and does not go to Keycloak by itself (so a sign-out never signs back in).
5. Signed in, `/sign-in` goes to the root.

### Requirement 4: Create an account (PR 2)

1. Keycloak's sign-in page has **Create an account** (Requirement 1.3), its own Register page. The app has no sign-up
   form and no organization name before sign-up (Q4).
2. After the account is made (and its email verified where the realm asks for it), the person is signed in and comes to
   `/welcome` (Requirement 5).
3. The e2e helper `signUpWithOrganization` signs up on Keycloak's Register page, then creates the organization on
   `/welcome`; its name and what it ends on (the organization's For you) stay the same.

### Requirement 5: Create your organization, `/welcome` (PR 3)

1. Shown after a sign-in when the person belongs to no organization (and is not on an organization's own address), and
   reachable from the switcher's **Create an organization**. Signed out, it goes to Keycloak first.
2. A small centered page titled **Create your organization**, as Jira's Create your site:
   - **Your organizations** first when the person has any (as Atlassian, CLOUD-12193), each a link to its For you.
   - **Name** (with the address it will get, `/{slug}`), **Create organization** (a standard organization), which
     opens its For you.
   - **Create an enterprise organization** (its own sign-in) when the deployment allows it, as today's panel.
   - **Waiting for an invitation?** "Ask your administrator to invite {email}. The invitation's email brings you back."
3. A name already taken, or any other refusal, shows the API's field error under the field.
4. System Admins see it like anyone (they can also create from System administration, unchanged).

### Requirement 6: Profile and sessions, `/session` (PR 3)

1. `/session` (address unchanged) is Personal settings › **Profile and sessions**, in the settings layout (GU-166):
   - **Profile:** name and email. (A **Change your password** link is left out, design gap G2: the app does not know the
     identity provider's account page; Keycloak's sign-in has **Forgot password**.)
   - **Sessions:** **Sign out** (this app) and **Sign out everywhere**, as today's `SignOutPanel`.
2. The organizations list and Create an organization leave the page (the switcher and `/welcome` have them); the
   account menu's **Profile and sessions** still opens it.
3. The developer panel's Session tab (GU-166) is unchanged.

### Requirement 7: The invitation and join pages (PR 4)

1. `/invite/{token}` and `/join/{token}` keep their addresses and their flows (who may accept, signing in or creating an
   account first, the outcomes).
2. Their look is the `/sign-in` page's: small and centered, the theme's colors and type, both schemes, a phone.
3. Signed out, their **Sign in** and **Create an account** go to Keycloak and come back to the page.

### Requirement 8: Both schemes, devices, text and accessibility

1. Colors, type and sizes from `src/theme/` (and the theme's CSS for Keycloak); light and dark both work; a phone.
2. Sentence case; strings in one place per file, ready for localization.
3. Every control has a name a test can find; each page has one `h1`.

### Requirement 9: Tests

1. Vitest: the return address (`buildReturnUrl` → `/sign-in`), the landing (`landingAction` moved), which pages need a
   session, the `/welcome` rule (no organization), the theme's contrast pairs.
2. .NET (PR 1): Requirement 1.6.
3. e2e: signed out, an organization page goes to Keycloak and back to it after sign-in; a sign-out shows "You are signed
   out." and does not sign back in; a sign-in error shows its message; sign-up on Keycloak's Register page leads to
   `/welcome`, which creates the organization; a person with organizations sees them on `/welcome`; Profile and
   sessions; an invitation accepted signed out; an enterprise organization's own address goes to its company sign-in;
   Keycloak's pages in our look (a screenshot in both schemes).
4. All suites pass; screenshots of Keycloak's sign-in and register, `/sign-in`, `/welcome`, Profile and sessions, and the
   invitation page, in both schemes and on a phone, for each PR.

## Not in this story

- The account console and the emails in our look (Q10).
- The organization picker's look and the pages' content (GU-168).
- The phone top bar (GU-173), renaming an organization (GU-170), the demo scripts (GU-171).
