# Requirements: Jira-style Addresses and the App Shell (GU-117)

## Context

Third story of Project Tracker (GU-114, brief `.kiro/specs/jira-light/brief.md`, gap G2, sections 3 and 4). Jira addresses work by the site's host and by keys (`acme.atlassian.net/browse/GU-12`), and its pages sit in one shell: a top bar, a sidebar for work, and a gear for administration. Project Tracker needs the same before projects (GU-113) and issues (GU-92) are built on it.

What exists (main after GU-116):

- **Addresses** (GU-112): every page that works in a scope lives under `/s/{levelKey}:{scopeId}/…`. The web app sends that scope as `X-GroundUp-Scope`, so each tab works in its own scope. Other pages: `/`, `/session`, `/wizard`, `/invite/{token}`, `/join/{token}`, `/mailbox`, `/diagnostics`.
- **Organizations** have a unique `Slug`, made from the name at creation, with a number added on a clash (`SlugGenerator`). An enterprise organization also has a `Subdomain`; `HostTenantResolver` finds it from the request's host, and `HostTokenReconciliationMiddleware` refuses a token for another organization on that host (`409 TENANT_SWITCH_REQUIRED`, or `401 REAUTH_REQUIRED` for an organization with its own realm).
- **Workspace** is Project Tracker's level under Tenant (no role inheritance). A workspace has a name and a description; no key.
- **Scope records** (`ScopeNodeInfo`, `ScopeItemDto`, the tree's nodes, `/auth/me`'s chain) carry level, id and name; no key.
- **Navigation**: a left menu with every page (Home, Members, Access, Invitations, Join links, Roles, Policies, Settings, Data, Setup, Session, Diagnostics, Mailbox), the **CHANGE** scope picker in the top bar (which also creates workspaces), Sign in or Sign out, and the Requests panel.

## Decisions (with Rob)

| # | Decision |
|---|---|
| D1 | The framework builds the general mechanism (a scope found by its level's key under its parent, and a resolve API). **Workspace gets a key now**, so `/acme/projects/WEB` works end to end in this story. GU-113 renames Workspace to Project and adds access levels, built-in roles and the create flow. |
| D2 | `GET /api/scopes/resolve?tenant=acme&level=workspace&key=WEB` answers with the scope's chain, or `404` when it does not exist or the caller may not open it (a private project's existence is not revealed). |
| D3 | **Slugs**: unique across the shared host; reserved words refused; organizations whose slug would be reserved get a number; slugs cannot be changed in this story. |
| D4 | A child organization has its own slug as the first segment, on the shared host (`/acme-west/…`) and on its parent's enterprise host (`acme.example.com/acme-west/…`). |
| D5 | A session without an organization lands on `/` (For you). |
| D6 | The gear is **organization** administration. In a project, its actions menu (**Project settings**) holds that project's administration. The **CHANGE** picker goes: projects are reached from the sidebar's **Projects**, organizations from the profile menu's **Switch organization**. |
| D7 | PRs: 117a framework (keys, resolve API, slug rules); 117b web routing by slug and key; 117c the shell (top bar, sidebar, gear, profile menu); 117d pages moved, TESTING.md, e2e. |
| D8 | Order after GU-117: GU-118 (permission keys) and GU-110 (related permissions), then GU-113, then GU-92. |
| D9 | Scope records carry an optional **Key** (an organization's slug, a workspace's key; null for System and for levels without keys). `IScopeHierarchy.FindByKeyAsync` is optional, null by default. |
| D10 | One address pattern: a scope's prefix, then `admin/{page}` for its administration. **System pages live under `/system/…` on every host**, enterprise hosts included: a SaaS operator must be able to administer the system from any host. |
| D11 | Workspace keys as Jira's: 2 to 10 characters, `A`–`Z` and `0`–`9`, starting with a letter; suggested from the name and editable at creation; unique within the organization ignoring case; fixed once created. No data migration: the dev environment is reset. |
| D12 | Reserved words: a built-in list in the auth module, extended by the application through options (Project Tracker adds its top-level routes). Checked in every flow that creates an organization. |
| D13 | Local subdomains use `*.localhost` (no hosts file): Vite's allowed hosts and Keycloak's redirect URIs accept it; an e2e test opens an enterprise organization on `acme.localhost:5173`. |
| D14 | A new tab resolves its address (one call, cached for the session: keys do not change), then loads the session in that scope. An address that does not resolve shows one message for "does not exist" and "you cannot open it". |
| D15 | `/acme` opens For you (`/acme/for-you`), a placeholder until GU-92. |
| D16 | **A System Admin on an enterprise host** signs in through the shared realm: `/system` pages there offer **Sign in as a System Admin**, and the host check lets a System session through on `/system` paths only. Sending them to the shared host instead would fail for a deployment with only enterprise hosts. |
| D17 | The shell and the pages say **Project** from this story (the Workspace level's display name changes). The code and the level key stay `workspace` until GU-113. |

## The addresses

On the shared host (`app.example.com`; `localhost:5173` in development). On an enterprise host (`acme.example.com`; `acme.localhost:5173`) the organization's own pages drop the `/acme` prefix; other organizations under it keep theirs.

| Page | Shared host | Enterprise host |
|---|---|---|
| For you (no organization) | `/` | (not used: the host names the organization) |
| For you | `/acme/for-you` | `/for-you` |
| Recent, Starred (placeholders) | `/acme/recent`, `/acme/starred` | `/recent`, `/starred` |
| Projects (all the person can open) | `/acme/projects` | `/projects` |
| A project's issues (placeholder) | `/acme/projects/WEB/issues` | `/projects/WEB/issues` |
| Project settings | `/acme/projects/WEB/admin/{members, access, roles, policies, settings}` | `/projects/WEB/admin/…` |
| Organization administration | `/acme/admin/{members, invitations, join-links, roles, policies, settings, projects}` | `/admin/…` |
| A child organization | `/acme-west/…` | `/acme-west/…` |
| System administration | `/system/admin/{members, roles, policies, settings, settings-definitions, organizations}` | the same |
| A role, a policy, a setting, a member's permissions | under the same prefix: `…/admin/roles/{roleId}`, `…/admin/policies/{policyId}`, `…/admin/settings/{key}`, `…/admin/members/{userId}/permissions` | |
| Not in a scope | `/session`, `/wizard`, `/invite/{token}`, `/join/{token}`, `/mailbox`, `/diagnostics` | the same |

Every page keeps the search parameters it has today (paging, search, sort).

## Requirements

### Requirement 1: Keys on scope records (framework)

1. `ScopeNodeInfo` and `ScopeItemDto` carry an optional `Key`. The Tenant hierarchy fills it with the slug; System has none.
2. Every API that returns scopes returns the key: the children list, the tree and the search (`/api/scopes/…`), `/auth/me`'s scope and chain, and the settings tree's nodes.
3. `IScopeHierarchy.FindByKeyAsync(parentLevelKey, parentScopeId, key)` finds a child by key under a parent, in one query; the default implementation returns null (the level has no keys). The Tenant hierarchy finds an organization by slug, ignoring the parent (slugs are unique).
4. Key comparison ignores case. The key in an address may be written in any case; links use the stored form.

### Requirement 2: The resolve API (framework)

1. `GET /api/scopes/resolve?tenant={slug}&level={levelKey}&key={key}` returns the scope (level, id, name, key) and its chain up to System, as `/auth/me` shows a scope.
2. `tenant` may be left out on an enterprise host: the host's organization is used. Left out on the shared host, the request is `400`.
3. `level` and `key` go together. Left out, the organization itself is resolved. `level` must be a level directly under Tenant (`400` otherwise).
4. The answer is `404` when the organization or the key does not exist, and when the caller may not enter the scope (the entry rule of GU-105 and GU-116). The body does not say which.
5. A signed-out caller is `401`.
6. The cost is a fixed number of queries: the slug, the key, the chain and the entry check.

### Requirement 3: Organization slugs (framework)

1. The auth module has a list of reserved slugs (at least `api`, `auth`, `admin`, `system`, `health`, `ready`, `swagger`); `AuthOptions` lets an application add its own.
2. `SlugGenerator` skips a reserved slug as it skips a taken one (`admin` becomes `admin-2`).
3. Every flow that creates an organization uses it: sign-up with an organization, creating an organization from a session, enterprise provisioning.
4. Slugs cannot be changed through any API in this story.
5. At startup, an organization whose slug is reserved is logged as a warning (from the seeded data of a deployment made before the list existed); it is not changed automatically.

### Requirement 4: Workspace keys (Project Tracker)

1. A workspace has a `Key`: 2 to 10 characters, `A`–`Z` and `0`–`9`, starting with a letter, stored in upper case, unique within its organization (a unique index on organization and key).
2. Creating a workspace takes a key. The web app suggests one from the name (the initials of its words, or its first letters, upper case, made unique by a number) and lets the person change it before saving.
3. A key that is taken is `409 KEY_TAKEN`; a key with the wrong form is `400` with a validation message.
4. The key cannot be changed after creation.
5. `WorkspaceScopeHierarchy` fills `Key` and implements `FindByKeyAsync`.
6. The dev environment is reset (`dev-reset.ps1`, `dev-setup.ps1`); no data migration.

### Requirement 5: Routing by slug and key (web)

1. The web app reads its address as in the table above and resolves it with Requirement 2 before loading a page in a scope. The answer is cached for the session.
2. The resolved scope becomes the tab's scope (`X-GroundUp-Scope`), as `/s/…` does today; moving to another scope clears what was loaded for the old one.
3. An address that does not resolve shows "This page does not exist, or you cannot open it" with a link to For you; it does not say which.
4. On an enterprise host, the web app learns the host's organization from the resolve API with no `tenant`.
5. `/s/…` addresses are removed. Every link in the app uses the new addresses, built from the keys on scope records.
6. A link copied from any page opens the same page, in the same organization and project, in a new tab, on the shared host and on a subdomain.

### Requirement 6: The shell (web)

1. **Top bar**: the logo (to For you), **Create** (a placeholder until GU-92), the gear, the profile menu, and the Requests panel (development aid, as today).
2. **Profile menu**: the person's name and email, **Switch organization** (their organizations; an enterprise organization opens on its own host), **Session**, **Sign out**. Signed out: **Sign in**.
3. **Sidebar**: For you, Recent, Starred, Projects. Projects lists the projects the person can open in the current organization (paged, searchable), each linking to its issues. No administration item.
4. **The gear**, a menu with sections, each item shown only when it applies:
   - **Organization**: Members, Invitations, Join links, Roles, Policies, Settings, Projects (every project, with **New project**).
   - **System** (System Admins): Members, Roles, Policies, Settings, Settings definitions, Organizations.
   - **Developer** (development only): Setup, Diagnostics, Mailbox.
5. **In a project**: its name and key at the top of the page, with an actions menu: **Project settings** (Members, Access, Roles, Policies, Settings).
6. Items the person lacks the permission for are shown disabled with the permission in a tooltip, as buttons are today.
7. The **CHANGE** picker is removed. Creating a workspace moves to the gear's Projects page (**New project**, with the key).
8. **System › Organizations** lists every organization (paged, searchable, from the scope listing of System's children) and opens each one's administration.

### Requirement 7: The pages moved (web)

1. Every existing page is reachable at its new address and keeps its behavior: Members (with a member's effective permissions), Invitations, Join links, Roles and a role, Policies and a policy, Settings and a setting, Settings definitions (today's Settings admin), System members, Access, Setup, Session, Diagnostics, Mailbox, the invitation and join pages.
2. The Data placeholder becomes the project's Issues placeholder.
3. Home becomes For you.

### Requirement 8: A System Admin on an enterprise host (framework and web)

1. On an enterprise host, a `/system` page for someone not signed in, or signed in through the organization's realm without System Admin, offers **Sign in as a System Admin**, which signs in through the shared realm and returns to the page.
2. The host check (`HostTokenReconciliationMiddleware`) lets a System Admin's session through on requests whose scope is System (`X-GroundUp-Scope` names System), and only those; every other request on that host follows the host's rules as today.
3. A System Admin signed in this way who opens an organization page on that host is treated as today (the host's organization and realm rules).
4. Tests: integration tests for the host check (a System Admin's request in the System scope passes; the same session's request in an organization's scope is refused as today; someone who is not a System Admin is refused in the System scope); e2e on `acme.localhost`.

### Requirement 9: Tests and documentation

1. Framework: unit tests for the slug rules and key comparison; integration tests for the resolve API (an organization, a workspace by key in any case, the enterprise host without `tenant`, `404` for a private workspace and for a missing key, `401`), with query counts.
2. Project Tracker: integration tests for workspace keys (create, `409 KEY_TAKEN`, the form, unchangeable).
3. Web: unit tests for parsing and building addresses on both kinds of host, the key suggestion, and the shell's menus by permission.
4. E2e: every spec moves to the new addresses; a new spec opens links in new tabs on the shared host and on `acme.localhost`, and checks that a private project's address shows the not-found message.
5. TESTING.md: every part uses the new addresses and the shell; a new part walks through addresses, the shell, and an enterprise organization on its subdomain.
6. ARCHITECTURE.md: keys on scope records, the resolve API, the address pattern.
