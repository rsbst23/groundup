# Tasks: Jira-style Addresses and the App Shell (GU-117)

Requirements: `requirements.md`. Design: `design.md` (section numbers below, § n; gaps G n are in § 12). One task group at a time; stop for review after each.

## PR 117a: Framework (keys, resolve, slugs, host check)

- [x] 1. Keys on scope records
  - [x] 1.1 `ScopeNodeInfo.Key` and `ScopeNode` key; `IScopeHierarchy.FindByKeyAsync` with the default implementation (§2)
  - [x] 1.2 Tenant hierarchy: the slug as `Key` in every read; `FindByKeyAsync` by `lower(Slug)`, skipping inactive and soft-deleted organizations (G2)
  - [x] 1.3 `ScopeItemDto`, `ScopeTreeNodeDto` and `SettingNodeDto` carry `Key`; every builder copies it (children, tree, search, `/auth/me`'s scope and chain, settings tree)
  - [x] 1.4 Test host `Team.Key` (unique per tenant), the fixture's keys, `TeamScopeHierarchy` keys and `FindByKeyAsync`; a `TeamKey` migration for the test host
  - [x] 1.5 Tests: `FindByKeyAsync` on Tenant and Team (any case, missing, inactive, deleted, another parent); keys in the children, tree, search, `/auth/me` and settings tree responses
  - [x] 1.6 All suites; commit
  - _Requirements: 1_

- [x] 2. The resolve API
  - [x] 2.1 `ResolvedScopeDto`; `IScopeDirectoryService.ResolveAsync` (§3): `401`, `level=system`, the organization by slug or by host, the host rule (G1), `level` and `key`, the chain, the entry rule, one `404` for not found and not allowed
  - [x] 2.2 `GET /api/scopes/resolve` on `ScopesController`; the scope header ignored on that path (G3), and the host check skips it (resolve applies the host's rule itself)
  - [x] 2.3 Tests: `ScopeResolveApiTests` (organization, team by key in any case, host's organization without `tenant`, child organization, another organization on a host, System for an admin and `404` for others, a private team, a missing key, the `400`s, `401`, a stale scope header); query counts at depth 1 and 3
  - [x] 2.4 All suites; commit; PR info if 117a passes about 15 files (then 3 and 4 are their own PR)
  - _Requirements: 2_

- [x] 3. Reserved slugs
  - [x] 3.1 `AuthReservedSlugs.BuiltIn`, `AuthOptions.ReservedSlugs`, `ReservedSlugs` (§4)
  - [x] 3.2 `OrganizationProvisioningService` skips a reserved slug as a taken one
  - [x] 3.3 `ReservedSlugStartupCheck` (one query, a warning per organization)
  - [x] 3.4 Tests: unit (`ReservedSlugs`, the union, case); integration (an organization named `Admin` gets `admin-2`, a word added by options is skipped, the startup warning)
  - [x] 3.5 All suites; commit
  - _Requirements: 3_

- [x] 4. The host check and System sign-in
  - [x] 4.1 `HostTokenReconciliationMiddleware`: a request whose chain contains the host's organization passes (§5)
  - [x] 4.2 `POST /auth/login?system=true`: the shared realm, `SystemSignIn` in the flow state; the callback gives a System Admin a tenantless session, anyone else `?error=SYSTEM_ADMIN_REQUIRED` (the callback's existing error form) and no session
  - [x] 4.3 Tests: a child organization and its team on the parent's host pass, an unrelated one is refused; a System Admin's System-scope request on a host passes, the same session in an unrelated organization is refused, a non-admin is refused at System; the authorization URL on a host with a realm (set in the test database); the callback for an admin and a non-admin
  - [x] 4.4 ARCHITECTURE.md: keys on scope records, the resolve API, the host check's chain rule
  - [x] 4.5 All suites; commit; PR info
  - _Requirements: 8_

## PR 117b: Workspace keys and routing by slug and key

- [x] 5. Workspace keys
  - [x] 5.1 `Workspace.Key`, `WorkspaceDto.Key`, the unique (`TenantId`, `Key`) index, migration `WorkspaceKey` (§7)
  - [x] 5.2 Validator; `WorkspaceService` create (upper case, `409 KEY_TAKEN`, the index mapped to the same; a create without a key gets the suggestion, so the current web form keeps working until 117c) and update (`400 KEY_CANNOT_CHANGE`; without a key it stays)
  - [x] 5.3 `GET /api/workspaces/key-suggestion?name=`
  - [x] 5.4 `WorkspaceScopeHierarchy`: `Key` in every read, `FindByKeyAsync`, the search matching name or key (G6). The level's display name **Project** (D17) moves to task 8: it renames the built-in Workspace Admin role and the texts the e2e specs check, which 117d rewrites
  - [x] 5.5 Project Tracker's reserved words from `src/routing/pageWords.json` added to `AuthOptions.ReservedSlugs` (G5)
  - [x] 5.6 Tests: create, upper-casing, `409`, `400` on the form, `400 KEY_CANNOT_CHANGE`, the suggestion with taken keys, search by key, every page word reserved
  - [x] 5.7 Dev reset and setup; all suites; commit
  - _Requirements: 4_

- [x] 6. Routing by slug and key (web)
  - [x] 6.1 `pageWords.json`; the router's rewrite (input and output, the `-` placeholder) (§6)
  - [x] 6.2 Resolution: `api/scopes.ts` `resolveScope`, `resolveScopeQueryOptions` (cleared on sign-in, sign-out, organization switch); `scopeHeaderApplies` leaves out resolve (G3)
  - [x] 6.3 The `/$org`, `/$org/projects/$key` and `/system` layout routes: resolve, sign in on `401` with the return URL, the not-found message, the tab's scope, the session; a key in another case replaced by its stored form
  - [x] 6.4 `scopeHref(scope, chain, page)`. `/` as in G10 moves to task 8: until the pages move, `/` keeps opening the old `/s/…` pages
  - [x] 6.5 Dev setup for `*.localhost`: Vite `allowedHosts`; the realm's redirect, web origin and post-logout URIs for `my-test-org`, `second-org` and `e2e-host` on `localhost:5173` (Keycloak takes no wildcard in a host; they load on the next reset); `auth.application.default-domain` is already `localhost` (dev-setup). Also: the Vite proxy keys are anchored to whole segments, so a slug such as `healthcare` is a page, and `setup` is a reserved slug
  - [x] 6.6 Tests: unit (the rewrite both ways, `scopeHref` on both hosts, the layout routes' outcomes)
  - [x] 6.7 All suites; commit; PR info
  - _Requirements: 5_

## PR 117c: The shell

- [x] 7. Top bar, menus, sidebar
  - [x] 7.1 `TopBar`, `ProfileMenu` (Switch organization, Session, Sign out; Sign in signed out) (§8)
  - [x] 7.2 `GearMenu`: Organization (from the organization's session), System, Developer; disabled items with the permission
  - [x] 7.3 `Sidebar`: For you, Recent, Starred, Projects (first 20, search, View all); the placeholders
  - [x] 7.4 `ProjectHeader` with **Project settings**; `/$org/projects` with `NewProjectForm` (the key suggestion); System › Organizations
  - [x] 7.5 The `/system` pages' **Sign in as a System Admin** on an organization's host
  - [x] 7.6 Tests: unit (the gear's items by permission and host, Switch organization's links, the key suggestion form)
  - [x] 7.7 All suites; commit; PR info
  - The new shell is used on the new addresses (`/$org/…`, `/system/…`); the `/s/…` pages keep the old layout until task 8 moves them. Gear and Project settings items point at the new admin addresses, which task 8 mounts.
  - _Requirements: 6, 8_

## PR 117d (one PR, two commits): The pages at their new addresses

- [x] 8. Pages moved
  - [x] 8.0 The Workspace level's display name becomes **Project** (D17, moved from 5.4)
  - [x] 8.0b `/` as in G10 (moved from 6.4)
  - [x] 8.1 Every page mounted at its new routes (Requirement 7's list); Data becomes the project's Issues placeholder; Home becomes For you
  - [x] 8.2 Every `/s/…` link replaced with `scopeHref` (41 files, G7)
  - [x] 8.3 The `/s/` routes and `NavMenu`, `ScopePickerDialog`, `ScopePath`, `SessionBanner`, `NewWorkspaceForm` removed
  - [x] 8.4 Tests: web unit tests updated; all suites; commit; PR info
  - Pages link and navigate relative to the current scope's `…/admin` (`routing/adminPaths.ts`, `adminLinks.tsx`), so one page component serves the organization, project and System prefixes (28 small route files). A setting's route parameter is `$settingKey` (a project route already has `$key`). Home's links and checks moved to Diagnostics. A child organization's gear also has Access.
  - 117d-1 and 117d-2 are one PR (Rob did not choose; it keeps e2e green at every merge): the e2e specs fail between the two commits.
  - _Requirements: 7_

### Second commit: E2e and documentation

- [x] 9. Specs and guides
  - [x] 9.1 Every e2e spec on the new addresses and the shell
  - [x] 9.2 `addresses.spec.ts`: new tabs on `localhost` and `acme.localhost`, a private project's address, a key in lower case, lost access with a cached resolve (G4), a System Admin on `acme.localhost/system/admin/members`
  - [x] 9.3 TESTING.md: every part on the new addresses; Part 11 "Addresses and the shell" (G8 explained)
  - [x] 9.4 ARCHITECTURE.md: the address pattern and the rewrite; Jira comments on GU-107 (redirect URIs and the cookie domain, G8) and GU-69 (invitation links on an organization's host, G9)
  - [x] 9.5 All suites, e2e; commit; PR info
  - _Requirements: 9_

## After the last PR

- Rob walks through TESTING.md Part 11; anything unclear or surprising becomes a fix.
- Jira: GU-117 Done; then GU-118 and GU-110.
