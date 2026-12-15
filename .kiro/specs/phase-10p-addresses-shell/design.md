# Design: Jira-style Addresses and the App Shell (GU-117)

Requirements: `requirements.md` in this folder (approved). This design says where each part lives and how it works; the tasks come after it is approved.

## 1. What the code does today (found while designing)

- **Every organization already has its own host.** `HostTenantResolver` takes the part before `.{auth.application.default-domain}` as a slug and finds any active organization with it, community or enterprise. `MyTenantDto.Subdomain` is filled only for enterprise organizations, so the web app only sends enterprise ones to their host. Nothing changes here: "an organization's host" below means any host that names an organization.
- **The host check refuses a child organization on its parent's host.** `HostTokenReconciliationMiddleware` compares the host's organization with the request's tenant and refuses any other (`403`, "This address serves another organization"). D4 (`acme.example.com/acme-west/…`) needs it to accept the host's organization and the organizations under it (section 5).
- **A System session already passes the host check.** A request in the System scope has no tenant (`TenantContext.TenantId` is empty), and the check lets those through. What D16 lacks is the sign-in: on an organization with its own realm, `/auth/login` always signs in through that realm (`AuthFlowService`: `realmOverride = tenant?.RealmName`). No organization has a realm yet (enterprise provisioning is GU-69), so D16 is built and tested with a realm set in the test database.
- **Slugs** are made in one place, `OrganizationProvisioningService` (sign-up with an organization and creating one from a session), with `SlugGenerator` and up to `MaxSlugRetries` attempts on a clash.
- **The router** (TanStack Router 1.170) supports URL rewrites (`rewrite: { input, output }` on the router), so one route tree can serve both kinds of host (section 6).

## 2. Keys on scope records (Requirement 1)

**Core** (`GroundUp.Core.Scopes`):

```csharp
public sealed record ScopeNodeInfo(Guid ScopeId, string Name, string? ParentLevelKey, Guid? ParentScopeId, string? Key = null);
```

**`IScopeHierarchy`** gets one member with a default implementation, so an application's hierarchy without keys needs no change:

```csharp
/// A child of the parent with this key (ignoring case), or null. Levels without keys return null.
Task<ScopeNodeInfo?> FindByKeyAsync(string parentLevelKey, Guid parentScopeId, string key, CancellationToken ct = default)
    => Task.FromResult<ScopeNodeInfo?>(null);
```

- **Tenant**: `Key` is the slug in every read (`GetAncestorsAsync`, `GetNodesAsync`, `GetChildrenAsync`, `SearchAsync`). `FindByKeyAsync` ignores the parent (slugs are unique) and compares `lower(Slug)`; the slug index is already unique.
- **System, FlatTenant**: no key (default).
- **Test host `Team`**: gets a `Key` column (`C00000` style in the fixture, unique per tenant), so the framework's tests cover `FindByKeyAsync` on an application level. Its test-only migration is regenerated.
- **`ScopeChain` nodes** (`ScopeNode`) carry the key too, so every chain the APIs return has it.

**Auth DTOs**: `ScopeItemDto(LevelKey, ScopeId, Name, string? Key = null)`, `ScopeTreeNodeDto` and `SettingNodeDto` get `Key`. `/auth/me`'s scope and chain are `ScopeItemDto`s, so they carry it. Every place that builds one copies the key from the node.

## 3. The resolve API (Requirement 2)

`IScopeDirectoryService.ResolveAsync(string? tenantSlug, string? levelKey, string? key)` in auth services, exposed as `GET /api/scopes/resolve?tenant=&level=&key=` on `ScopesController`. It returns `OperationResult<ResolvedScopeDto>`:

```csharp
/// The scope an address names (GU-117), with the scopes above it, most specific first, ending at System.
public sealed record ResolvedScopeDto(ScopeItemDto Scope, IReadOnlyList<ScopeItemDto> Chain);
```

Steps:

1. No signed-in user: `401`.
2. `level=system` with no tenant and no key: System, for a System Admin; `404` for anyone else. (The web app's `/system/…` pages use this; the System scope id stays the server's business.)
3. The organization: by `tenant` (the Tenant hierarchy's `FindByKeyAsync`), else the host's organization (`HostResolvedTenant`); neither: `400 TENANT_REQUIRED`.
4. With `level` and `key` (both or neither, else `400`): `level` must be a level directly under Tenant other than Tenant itself (`400 LEVEL_NOT_UNDER_TENANT`); the child is that level's `FindByKeyAsync` under the organization.
5. The chain (`IScopeChainService`, cached) and the entry rule (`ScopeEntryRule.CanEnterAsync`, as the scope picker uses). Not found and not allowed are the same `404` with the same message, "Not found".

Queries: the slug (1), the key (1), the chain (2 on a cold cache, 0 warm), the entry rule (1 to 3). An integration test counts them and checks the count is the same for a top-level organization and a child organization at depth 3.

## 4. Slugs (Requirement 3)

- **`AuthReservedSlugs.BuiltIn`** (auth core): `api`, `auth`, `admin`, `system`, `health`, `ready`, `swagger`, `s`.
- **`AuthOptions.ReservedSlugs`** (`List<string>`), added by the application. Project Tracker adds its top-level words: `for-you`, `recent`, `starred`, `projects`, `browse`, `session`, `wizard`, `invite`, `join`, `mailbox`, `diagnostics`.
- **`ReservedSlugs`** (auth services, singleton): the union, lower case, `IsReserved(slug)`.
- **Generator**: `OrganizationProvisioningService` skips an attempt whose slug is reserved, as if it were taken, so `Admin` becomes `admin-2`. `SlugGenerator` itself stays a pure function.
- **Startup check**: `ReservedSlugStartupCheck`, an `IHostedService` in auth services: one query for organizations whose slug is reserved; a warning per organization (id and slug); nothing changed.
- **No slug change**: there is no API that changes a slug today; a test keeps it that way (`TenantDto` updates ignore it).

## 5. The host check (D4, D16; Requirement 8)

`HostTokenReconciliationMiddleware`, when the request names a scope (`RequestScope.Scope` set) whose organization is not the host's:

- **Allowed** when the host's organization is on the request's chain (the request is in a child organization, or in a project of one, under the host's organization). The chain is already loaded by `RequestScopeResolutionMiddleware`.
- **Refused as today** (`403`) otherwise.

Requests in the System scope are unchanged (they already pass). A test pins it: a System Admin's request in the System scope passes on an organization's host; the same session's request in an unrelated organization's scope is refused; someone who is not a System Admin is refused in the System scope (by the scope resolution, `403 INVALID_SCOPE`, as today).

**Signing in as a System Admin on an organization's host:**

- `POST /auth/login?system=true`: no realm override (the shared realm), whatever the host. The flow state records `SystemSignIn`.
- Callback with `SystemSignIn`: a System Admin gets a tenantless session (`IssueTenantlessSessionAsync`, as at System today) and is sent to the return URL; anyone else is sent back with `?error=SYSTEM_ADMIN_REQUIRED` (the callback's existing error form) and no session.
- Web: on an organization's host, a `/system/…` page for someone who is not a System Admin shows "System administration needs a System Admin sign-in" with **Sign in as a System Admin**.
- Tests: integration (the authorization URL uses the shared realm on a host whose organization has a realm; the callback for an admin and for a non-admin, with the test identity provider); e2e on `acme.localhost` (Sam, a System Admin, opens `/system/admin/members` there).

## 6. Addresses in the web app (Requirement 5)

**One route tree, two kinds of host.** Routes live under `/$org/…` and `/system/…`. The router's URL rewrite maps the organization's own host onto them with a placeholder segment `-`:

- **Input** (address → route): when the first segment is a page word (`for-you`, `recent`, `starred`, `projects`, `admin`, `browse`), insert `-`: `/projects/WEB/issues` becomes `/-/projects/WEB/issues`.
- **Output** (route → address): `/-/…` drops the `-`.
- `$org = '-'` resolves with no `tenant` (the host's organization). On the shared host that is `400 TENANT_REQUIRED`, shown as the not-found message.

So the app never needs to know which kind of host it is on before the first call, and every link is built the same way. Page words are reserved slugs (section 4), so a slug never collides with one.

**Routes:**

| Route | Page |
|---|---|
| `/` | signed out: sign-in (today's Session content); signed in: the current organization's For you, or For you without an organization |
| `/$org` | redirect to `/$org/for-you` |
| `/$org/for-you`, `/$org/recent`, `/$org/starred` | placeholders |
| `/$org/projects` | the projects the person can open |
| `/$org/projects/$key/issues` | placeholder (today's Data) |
| `/$org/projects/$key/admin/{members, access, roles, policies, settings}` | Project settings |
| `/$org/admin/{members, invitations, join-links, roles, policies, settings, projects}` | organization administration |
| `/system/admin/{members, roles, policies, settings, settings-definitions, organizations}` | System administration |
| `…/admin/roles/$roleId`, `…/admin/policies/$policyId`, `…/admin/settings/$key`, `…/admin/members/$userId/permissions` | under each prefix |
| `/session`, `/wizard`, `/invite/$token`, `/join/$token`, `/mailbox`, `/diagnostics` | unchanged |

The pages under `admin/` are the existing page components, mounted at each prefix (one component, three routes where a page exists at several scopes), so their behavior does not change.

**Opening an address** (replaces `/s/$scope`'s `beforeLoad`):

1. `$org` (and `$key` under `projects/`) are resolved with `resolveScopeQueryOptions(org, level, key)`: React Query, `staleTime: Infinity`, cleared on sign-in, sign-out and organization switch (the answer depends on the user).
2. `401`: sign in with `returnUrl` = this address, then back.
3. `404` or `400`: "This page does not exist, or you cannot open it", with a link to For you.
4. Otherwise the resolved scope becomes the tab's scope (`setRequestScope('{level}:{id}')`), exactly as today, and the session is loaded in it.

**Building links**: `scopeHref(scope, chain, page)` from the keys on scope records: a workspace → `/{org}/projects/{KEY}`, an organization → `/{slug}`, System → `/system`; on the organization's own host the router's output rewrite turns `/{hostSlug}/…` into `/…` (the resolved host organization's slug is known after the first resolve). Unit tests cover both hosts.

**Keys in any case**: `/acme/projects/web` resolves (the API ignores case); the page then replaces the address with the stored form (`WEB`) without a new history entry.

## 7. Workspace keys (Requirement 4)

- `Workspace.Key` (`string`, max 10), `WorkspaceDto.Key`. EF: required, unique index on (`TenantId`, `Key`). A new migration `WorkspaceKey`; the dev environment is reset, so it needs no default for existing rows.
- `WorkspaceDtoValidator`: `^[A-Z][A-Z0-9]{1,9}$` after upper-casing (the service upper-cases before validating).
- `WorkspaceService.CreateAsync`: upper-case, validate, check the key is free in the organization (`409 KEY_TAKEN`); the unique index is the backstop, mapped to the same error. `UpdateAsync` with a different key: `400 KEY_CANNOT_CHANGE`.
- `GET /api/workspaces/key-suggestion?name=`: the initials of the name's words (one word: its first letters), 2 to 10 characters, upper case, `A`–`Z` and `0`–`9`, then the first free one of `KEY`, `KEY2`, `KEY3`, … in the organization (one query for the keys starting with the base). The New project form calls it as the name is typed (debounced) and lets the person edit the key.
- `WorkspaceScopeHierarchy`: `Key` in every read; `FindByKeyAsync` under a tenant.
- The level's display name becomes **Project** (D17); its key stays `workspace`.

## 8. The shell (Requirement 6)

Components in `src/features/shell/`: `TopBar`, `ProfileMenu`, `GearMenu`, `Sidebar`, `ProjectHeader`. `AppLayout` uses them; `NavMenu`, `ScopePickerDialog`, `ScopePath` and `SessionBanner` go. `NewWorkspaceForm` becomes `NewProjectForm` on the gear's Projects page.

- **Permissions for the gear**: the gear's Organization items depend on the organization's permissions, which differ from a project's. The gear reads the session in the organization's scope (`sessionQueryOptions('tenant:{id}')`, cached per scope), whichever page is open. System items need `isSystemAdmin`. Developer items: `import.meta.env.DEV`.
- **A disabled item** shows the permission it needs in a tooltip (the existing `PermissionButton` behavior, as a menu item).
- **Switch organization**: the person's organizations (`/auth/me/tenants`); a community organization opens at `/{slug}/for-you` on the current host, an enterprise one at `https://{subdomain}.{domain}/for-you`.
- **Sidebar Projects**: the first 20 projects the person can open in the current organization (`/api/scopes/tenant/{id}/children?level=workspace`, which now has keys), a search box, and **View all** (the `/$org/projects` page).
- **Project header**: on every page under `/$org/projects/$key/`: the name, the key, and **Project settings** (a menu of its admin pages, each disabled without its permission at the project).
- **System › Organizations**: System's children at the Tenant level, paged and searchable (the existing children API), each linking to `/{slug}/admin/members`.

## 9. Tests (Requirement 9)

- **Framework unit**: `ReservedSlugs`, the generator skipping reserved slugs, key comparison, the host check's chain rule (with substitutes).
- **Framework integration**: the resolve API (organization by slug, workspace-like `team` by key in any case, the host's organization with no `tenant`, a child organization, System for an admin and `404` for others, `404` for a private team and a missing key, `400`s, `401`, query counts); the host check (section 5); System sign-in (section 5); `FindByKeyAsync` on the three hierarchies; keys in the children, tree, search, `/auth/me` and settings tree responses.
- **Project Tracker integration**: workspace keys (create, upper-casing, `409 KEY_TAKEN`, `400` on the form, `400 KEY_CANNOT_CHANGE`, the suggestion with a taken key).
- **Web unit**: the rewrite (both directions), `scopeHref` on both hosts, the key suggestion form, the gear's items by permission and host.
- **E2e**: every spec on the new addresses; `addresses.spec.ts`: a project page opened in a new tab on `localhost` and on `acme.localhost`, a private project's address shows the not-found message, `/acme/projects/web` becomes `/acme/projects/WEB`, a System Admin signs in on `acme.localhost/system/admin/members`.
- **Dev setup for `*.localhost`**: Vite `allowedHosts` adds `.localhost`; the dev realm's client accepts `http://*.localhost:5173/*` as redirect and post-logout URIs (realm as code, GU-106); `auth.application.default-domain` is `localhost` in Development.

## 10. Documentation

- TESTING.md: every part on the new addresses and the shell; a new Part 11 "Addresses and the shell": links in new tabs, keys, a private project's address, an organization on its subdomain, a child organization on its parent's host, a System Admin on an organization's host.
- ARCHITECTURE.md: keys on scope records, the resolve API, the host check's chain rule, the address pattern and the rewrite.

## 11. Task groups and PRs

| PR | Task groups |
|---|---|
| 117a (framework) | 1. Keys on scope records and `FindByKeyAsync`. 2. The resolve API. 3. Reserved slugs. 4. The host check's chain rule and System sign-in. If it passes about 15 files, it splits after group 2. |
| 117b (Project Tracker API and web routing) | 5. Workspace keys and the suggestion. 6. Routing by slug and key: the rewrite, the routes, resolution, `scopeHref`, the dev setup for `*.localhost`. |
| 117c (shell) | 7. Top bar, profile menu, gear, sidebar, project header, System › Organizations, New project. |
| 117d (pages and docs) | 8. Every page at its new address; the old `/s/` routes and components removed. 9. E2e specs, `addresses.spec.ts`, TESTING.md, ARCHITECTURE.md. |

Workspace keys move from 117a to 117b (Project Tracker code next to the routing that uses it); the framework PR holds only framework code.

## 12. Gap analysis (after approval)

Found while checking the requirements and this design against the code. Each is a change to the sections above.

| # | Gap | Change |
|---|---|---|
| G1 | **Resolve on another organization's host.** On `acme.example.com`, `/other-org/…` would resolve, then every request in it would be refused by the host check. | Resolve (section 3, step 3): on an organization's host, the organization must be the host's or under it; otherwise `404`. |
| G2 | **Inactive and deleted organizations.** The host resolver skips inactive organizations; `FindByKeyAsync` must too. | The Tenant hierarchy's `FindByKeyAsync` skips inactive and soft-deleted organizations (`404`). |
| G3 | **A stale scope header on resolve.** Moving from project A to project B in one tab, the resolve call would still carry A's `X-GroundUp-Scope`; the scope middleware checks it before the controller runs. | `scopeHeaderApplies` leaves out `/api/scopes/resolve`; the API's scope resolution ignores the header on that path. |
| G4 | **The resolve cache and lost access.** A cached answer says a project opens after the person lost access. | No change, recorded: the session load in the scope (and every API call) is the real check, and refuses as today (GU-116 10.5); the cache only saves the resolve call. A test covers it in `addresses.spec.ts`. |
| G5 | **Two lists of page words.** The web app's rewrite list and Project Tracker's reserved slugs must agree. | The page words live in one file, `ProjectTracker.Web/src/routing/pageWords.json`, which the web app imports. Project Tracker's API adds them to `AuthOptions.ReservedSlugs` from its own list, and a Project Tracker test reads the JSON file and checks that every word is reserved. |
| G6 | **Finding a project by key.** Jira finds a project by its key in search; here the sidebar search and the project list match names only. | `WorkspaceScopeHierarchy` matches the search term against the name or the key (children list and search). |
| G7 | **Links in 41 web files** use `/s/…` today (98 places). | 117d is split: 117d-1 moves the pages and their links (task 8), 117d-2 the e2e specs and docs (task 9). |
| G8 | **Sign-in and sign-out on a subdomain.** With a two-label default domain the cookie is `Domain=.{domain}`, shared by every host. With the dev domain `localhost` the writer set `Domain=.localhost`, which browsers refuse on `acme.localhost`, so a subdomain could not sign in at all (found by e2e 11.5). Keycloak takes no wildcard inside a host name, so production cannot use `https://*.{domain}/*`: each organization's host must be registered, or the callback stays on the shared host (GU-107 decides). | `AuthCookieWriter` writes host-only cookies for a single-label domain: each dev host signs in on its own, and Keycloak's session makes it silent. TESTING.md Part 11 says why; GU-107 (production realm settings) gets a comment on the redirect URIs. |
| G9 | **Invitation links** use one accept URL (`auth.invitations.accept-url`), on the shared host. | No change: `/invite/{token}` works on any host. Links on an organization's own host are left for GU-69 (enterprise flows); a comment there. |
| G10 | **`/` for a signed-in person** needs "the current organization". | The token's tenant (the default after sign-in), as `/auth/me` says without a scope header; on an organization's host, that organization. |
