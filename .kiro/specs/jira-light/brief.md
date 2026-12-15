# Project Tracker (Jira Light): Design Brief (GU-114)

How Jira Cloud works on the points that shape a product, mapped to GroundUp, with what GroundUp lacks. The stories come from this brief once it is agreed. Jira Light, not the whole of Jira: the aim is the same structure and the same way of working, with a small set of features.

Sources: Atlassian's documentation and announcements, checked December 2026 (links at the end). Jira's own terms changed in 2025: projects are now **spaces** and issues are **work items**; only the names changed ([space rename](https://jirareleases.atlassian.com/announcements/jira-spaces-a-new-name-that-matches-how-you-really-work), [work items](https://www.atlassian.com/software/jira/guides/issues/overview)).

## 1. The hierarchy

| Jira | What it is | GroundUp today | Jira Light |
|---|---|---|---|
| Atlassian organization | Above sites: users, verified domains, SSO, user provisioning; one company can have several sites | Parent tenant over child tenants | The same: an enterprise customer's parent organization |
| Site (`acme.atlassian.net`) | Where everything lives; its own address; its own users and admins | Tenant ("organization" in the console), optional subdomain (GU-77) | The organization; its own subdomain for enterprise customers |
| Space (project), key `GU` | A container of work items, with its own access, roles and settings | A scope level (today the sample's Workspace) | **Project**, a level below the organization, with a key |
| Work item (issue) `GU-12` | Typed (Epic, Story, Task, Bug, Sub-task), with a status from a workflow | — | **Issue**, data inside a project (not a scope) |
| Board, list, backlog, timeline | Views of a project's work items | — | The list first; a board later |
| Filter, dashboard | Saved searches and their gadgets, shareable | — | Later |

Below a project there is no further scope: nobody gets a role on one work item. Jira's own per-item restriction (issue security levels) maps to the planned Security module.

## 2. Sign-up and sites

- **Jira**: signing up creates a site and its address; the first screen creates a first space from a template; then the creator invites teammates (by email, or by a link anyone with an approved domain can use). On a site, admins can turn on **verified domains**: anyone with a company email may join.
- **Enterprise**: in the Atlassian organization, the company verifies its domain, connects its identity provider for SSO (Atlassian Guard), and its users become managed accounts.
- **GroundUp**: the flows exist: sign up and create an organization (flow 1), invitations (flow 2), join links (flow 3), enterprise first admin with its own realm (flow 4), enterprise SSO auto-join by email domain (flow 5), several organizations per person (flow 6). Subdomains exist (GU-77).
- **Jira Light**: two kinds of organization.
  - **Community**: on the shared address (`app.example.com`), created by signing up; a person may belong to several.
  - **Enterprise**: its own subdomain (`acme.example.com`), its own sign-in (realm, SSO), domain auto-join.
  - After creating an organization, the first screen offers "Create your first project"; then invite people.

## 3. Addresses

- **Jira**: the site is the host; inside it, addresses use keys, not ids: a space's board `/jira/software/projects/GU/boards/1`, a work item `/browse/GU-12`, a list of work items with the one open in a side panel `…?selectedIssue=GU-12`, "For you" `/jira/your-work`. Each browser tab works on what its address names.
- **GroundUp today** (GU-112): `/s/{levelKey}:{scopeId}/...`, ids in the path, the scope sent as `X-GroundUp-Scope`.
- **Jira Light (proposal)**:
  - Enterprise organization (own host): `acme.example.com/projects/WEB/issues`, `acme.example.com/browse/WEB-12`.
  - Community organization (shared host): the organization's slug first: `app.example.com/acme/projects/WEB/issues`, `app.example.com/acme/browse/WEB-12`.
  - The web app turns the address into the request's scope: it asks the API for the scope of a slug and a key (one call, cached), then sends `X-GroundUp-Scope` as today. GU-112's per-tab scope stays; only the address changes.
  - Old `/s/...` addresses go (nothing is deployed).

## 4. Navigation

- **Jira** (the 2025 navigation, [overview](https://support.atlassian.com/jira-software-cloud/docs/what-is-the-new-navigation-in-jira/)):
  - **Top bar**: product logo, search, **Create** (a work item in any space), notifications, help, **settings** (the gear: Jira administration), the profile menu.
  - **Sidebar**: For you (work assigned to me, recent), Recent, Starred, **Spaces** (starred and recent spaces, then all), Filters, Dashboards, Teams, customizable.
  - **In a space**: its name with an actions menu (… › Space settings), and **tabs across the top**: Summary, Board, List, Backlog, Timeline, Calendar, Reports, and so on ([navigation change](https://support.atlassian.com/navigation/docs/change-communication-template-for-admins/)).
  - **Administration** (the gear): System, Spaces (all spaces, categories), Work items (types, fields, workflows, priorities), User management (on admin.atlassian.com: users, groups, product access, domains, SSO).
- **Jira Light (proposal)**:
  - Top bar: logo (home: For you), search (later), **Create** (an issue, choosing the project), the gear, the profile menu (profile, Session, Sign out).
  - Sidebar: For you, Recent, Starred, Projects; Filters and Dashboards later.
  - In a project: its name with an actions menu (Project settings), tabs **List** (the issues) and later Summary and Board.
  - The gear: **Organization**: Members, Invitations, Join links, Roles, Policies, Settings; **Projects** (all projects); **Work items** (later: types, statuses); at System, for System Admins: System members, Settings admin, organizations; **Developer** (only in development): Setup, Diagnostics, Mailbox.
  - The console's current pages move into this structure; no left-navigation admin items remain.

## 5. Access and permissions

- **Jira, site level**: product access (who is a Jira user on the site); **global permissions** granted to groups: Administer Jira, Browse users and groups, Share dashboards and filters, Bulk change, Create team-managed spaces ([global permissions](https://community.atlassian.com/learning/lesson/configure-global-permissions-in-jira)). Jira admins can see every space, private ones included.
- **Jira, space level** (team-managed spaces, [permissions](https://confluence.atlassian.com/spaces/JIRASOFTWARECLOUD/pages/959283605/Overview+of+permissions+in+next-gen+projects)):
  - **Access level**: **Private** (only people with a role in the space, and Jira admins), **Limited** (everyone on the site may view and comment: they get the Viewer role), **Open** (everyone on the site may view, create and edit).
  - **Roles**: Administrator, Member, Viewer (fixed permissions), plus **custom roles** with chosen permissions; people and groups are added to the space with a role.
- **GroundUp today**: permissions (`module.action` keys) in policies, policies on roles, roles given at a scope; one built-in Admin per level; the parent's roles count below a level only if the level inherits roles; Deny; a scope's creator becomes its Admin; `-below` permissions (settings, scopes).
- **Jira Light (proposal)**:
  - Organization level: the organization's roles (Tenant Admin and custom roles) hold the global permissions, for example `projects.create`, `members.browse`.
  - Project level: built-in roles **Administrator** (the level's Admin), **Member**, **Viewer**, and custom roles (the existing role and policy pages at the project).
  - **Access level** per project: Private, Limited, Open. Limited and Open give every member of the organization the project's Viewer or Member role **without a membership row**.
  - Tenant Admins see every project, private ones included (as Jira admins).

## 6. What GroundUp lacks

| # | Gap | Why Jira Light needs it | Where |
|---|---|---|---|
| G1 | Application concepts in the framework: `RoleType.Workspace` (a role users created; to be `Custom`), "workspace" in framework comments and tests, framework tests running on the sample's `Program` | The framework must not know an application's levels | Framework cleanup story |
| G2 | Addresses by slug and key, and an API that resolves them to a scope | Jira-style addresses (section 3) | Framework (scopes: lookup by a level's natural key) and the app |
| G3 | **Implicit access from the parent scope per scope**: "every member of the organization has the Viewer role in this project" without a row per person; today role inheritance is per level, not per scope | Project access levels (section 5) | Framework (permission check), the biggest design item |
| G4 | **Groups** (grant a role to a group of people) | Jira grants space roles and global permissions to groups | Later (BUILD_PHASES Phase 12 already notes group grants) |
| G5 | Per-user lists: starred and recent items | For you, Recent, Starred | A small per-user store in the app; maybe a framework module later |
| G6 | Search across a scope's children (my issues in every project I can see) | For you, My work | App queries over the projects the person can open (the check exists; the listing needs care for Open and Limited projects) |
| G7 | Work item keys per project (a counter per project) | `WEB-12` | App |
| G8 | Workflow, notifications, comments, attachments, import, webhooks | The rest of Jira | The planned modules, one story each, later |

## 7. Decisions (with Rob)

| # | Decision |
|---|---|
| D1 | The product is **Project Tracker**. |
| D2 | **Project** and **Issue**, Jira's classic terms (still used in its keys, addresses and API). |
| D3 | Addresses as in section 3: the host for an enterprise organization, the organization's slug first on the shared host, keys inside. |
| D4 | Project access levels (Private, Limited, Open) **now**, so the permission design (G3) is settled before projects exist. |
| D5 | Groups later. |
| D6 | The sample becomes Project Tracker; the framework's integration tests get their own small host. |
## 8. Stories, in order

1. **Framework cleanup** (GU-115, G1): `RoleType.Custom`; neutral wording; the framework's integration tests on their own host with neutral test levels; squash the migrations (one initial migration per DbContext, the migration-only tests removed); reset.
2. **Implicit access per scope** (GU-116, G3): the design for "members of the parent get this role here", in the permission check and the scope listing; query counts.
3. **Addresses and the app shell** (GU-117, G2, section 4): slug and key addresses, their resolution, the top bar, sidebar, gear and profile menus; the console's pages moved into the structure. The Workspace level gets its key here, so the addresses work before projects exist.
4. **Permission keys** (GU-118, GU-110): one key per operation in every module, and related permissions suggested in the policy editor, before projects and issues add their keys.
5. **Projects** (GU-113, reshaped): the level, its key, create (from the sidebar's Projects and the gear's Projects), the project's actions menu and settings, access level, roles Administrator, Member, Viewer.
6. **Issues** (GU-92, reshaped): the entity and keys, the list with column filters, the side panel, the global Create, For you.
7. Later, one story each: Recent and Starred, a board, statuses and workflow, comments, attachments, notifications, filters, import, webhooks, an MCP server.
