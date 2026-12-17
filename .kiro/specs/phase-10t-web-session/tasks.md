# Tasks: Web App Sign-In, Session and Tenants (GU-89)

Execute one top-level task at a time. After each: web build, lint and tests (the .NET code does not change), commit, stop for review.

Baselines (main after #55): web 70 / 0; unit 2010 / 0; integration 539 / 0; sample 22/22.

Requirements: `requirements.md`. Design: `design.md`. One PR (branch `phase-10/web-session`).

## Gap analysis (before tasks)

- **`next` survives the callback.** `CallbackRedirect` parses the return URL's query and rebuilds it, so `next` comes back decoded and re-encoded with the same value. A test in task 1 checks `buildReturnUrl` output is a valid API return URL (`ReturnUrlRules` accepts it), and the GU-87 tests already cover keeping existing query values.
- **`set-tenant` can answer `{ tenants }`** (selection still required). The app always sends a tenant id, so any 200 is success; the session refetch shows the result.
- **Node test environment.** The return logic takes a location object instead of reading `window`, so it runs under Vitest without a DOM. Only `useStartSignIn` touches `window`.
- **Sign out of this app** is a cookie POST, so it needs CSRF; `apiFetch` handles it, and `onSessionChanged` drops the token afterwards.
- **The tenant picker after sign-in** comes back as `result=tenant_picker`; the organization list moves to the top (requirement 3.7) based on the session, not only the outcome, so a reload still shows it first.

## Tasks

- [x] 1. Endpoint functions, return logic and messages (design 1, 2, 4 messages)
  - [x] 1.1 `api/types.ts` and `api/auth.ts`: `login`, `signup`, `setTenant`, `refreshSession`, `createOrganization`, `leaveTenant`, `logout`
  - [x] 1.2 `features/session/returnTo.ts` (`isAppPath`, `pageToReturnTo`, `buildReturnUrl`); `sessionSearchSchema` gains `next`
  - [x] 1.3 `features/session/outcomeMessages.ts` (also `FLOW_FAILED`)
  - [x] 1.4 Tests: `auth.test.ts` (8), `returnTo.test.ts`, `sessionSearch.test.ts` additions, `outcomeMessages.test.ts`. Noted: while signed out, no CSRF token is kept, so each POST first gets a 401 from `/auth/csrf` (one extra call, harmless; the request is sent without the header as intended)
  - [x] 1.5 Check: web build, lint (0 problems), tests 117 / 0

- [x] 2. The Session page and the sign-in entry points (design 3, 4, 5)
  - [x] 2.1 `useStartSignIn`, `useSessionActions`
  - [x] 2.2 Session page sections: `CallbackOutcome` with landing handling (outcome kept in state, address cleared, `next` followed with `replace`, guarded against the development double render), `SignedOutPanel`, `SessionDetails`, `OrganizationsPanel` (switch, leave with confirmation, enterprise rows), `CreateOrganizationForm` (with "Switch to it"), `SignOutPanel`
  - [x] 2.3 `SessionButton` in the top bar; the banner's sign-in button; `ErrorPanel` "Sign in again" starts a sign-in with `forceLogin`. The countdown hook moved to `features/session/useNow.ts` (shared by the banner and the session details; lint refuses `Date.now()` during render)
  - [x] 2.5 After Rob's first run (the picker kept him on the Session page and lost `next`): the organization picker is an app-wide dialog. `landing.ts` (`landingAction`) decides where to go and whether to open it; `tenant_picker` now continues to `next` with the dialog open there. `pickerRequest.ts` holds the open flag; `TenantPickerDialog` in `AppLayout`; the banner's **Choose organization** button. `onSessionChanged` now also clears every non-session query (old tenant's data never shown under the new one); refresh and create organization use the new `onSessionRefreshed`. Requirements 1.3, 3.6, 3.8 and decision 6, and design 4, updated. Tests: `landing.test.ts`, two in `sessionQuery.test.ts` (125 / 0)
  - [x] 2.6 Rob: the top-bar **Sign out** signs out everywhere (app and Keycloak). The Session page keeps both buttons for testing. Requirement 4.1 and design 5 updated
  - [x] 2.4 Check: web build, lint (0 problems), tests 117 / 0. Smoke run against the API through the dev server: `POST /auth/login?returnUrl=/session?next=%2Fdata%3Fpage%3D2` accepted; a provider error on that flow comes back as `302 /session?next=%2Fdata%3Fpage%3D2&error=IDP_ERROR&idpError=access_denied`, so `next` survives the callback. The browser parts (Keycloak form, landing, switch, sign-out) are in task 3's manual run

- [x] 3. Testing manual, manual run, PR
  - [x] 3.0 Found while writing Part 3: `createOrganization` sent `{ name }`, but the API's `CreateOrganizationRequestDto` field is `organizationName`, so the API would have answered 400. Fixed, and the test now checks the field name
  - [x] 3.1 TESTING.md Part 1 steps 1.2 and 1.3 use the top-bar buttons; Part 2 with the Sign in button (Swagger only for the refused return URL and the private-window error); Part 3 (the API guide's Parts 2 to 10 and 14.1 to 14.3 from the web app, with the picker dialog); the parts-to-come table renumbered; the API guide's Parts 2 to 10 and 14 point to Part 3
  - [ ] 3.2 Parts 2 and 3 by hand: left for Rob. Rob's runs so far (2026-11-27): sign-in from Members returns to Members for a one-organization user; for a two-organization user, the picker dialog opens on Members and switching works; the top-bar Sign out signs out everywhere. Run again on 2026-12-16 (Rob, with the Claude Chrome extension): Part 2: 2.1, 2.2 and 2.4 pass, 2.3 not run (needs a private window); Part 3: 3.1 to 3.4 pass, with four differences fixed in GU-113's walkthrough PR (the picker marked an organization current without a current one; the Session page said "You do not belong to any organization" while the list loaded; Diagnostics without an organization gives PERMISSION_REQUIRED, the manual said TENANT_REQUIRED; Switch takes you to the organization's For you page, the manual implied Session). Not run: 3.5 to 3.10. The task stays open for them
  - [x] 3.3 Full check: web build, lint (0 problems), tests 125 / 0; .NET unchanged (unit 2010 / 0, integration 539 / 0, sample 22/22); pushed
  - [ ] 3.4 Jira: GU-89 comment; Done after merge
