# Requirements: Projects (GU-113)

Third story of Project Tracker (GU-114, brief `.kiro/specs/jira-light/brief.md`). The sample's Workspace, a leftover of the earlier store idea, becomes **Project**, the container of issues, as in Jira. Everything here is Project Tracker (the sample app). GroundUp gains nothing: it already provides the scope level, the implicit role (GU-116), the addresses (GU-117) and the permission keys (GU-118).

## Decisions

| # | Decision |
|---|---|
| D1 | **Rename everything**: entity, table, `/api/projects`, level key `project`, permission keys, web routes, labels, tests, e2e, docs. Nothing is deployed, so there is no data migration; the dev database is reset (`dev-reset.ps1`, `dev-setup.ps1`), as in GU-118. |
| D2 | **Administrator, Member and Viewer are Project Tracker roles**, seeded once per organization and shared by all its projects (Jira's built-in roles). They are assignable at the project level. The Administrator is the level's built-in Admin role. |
| D3 | **Access level** maps onto the implicit role of GU-116: Private is none, Limited is Viewer, Open is Member. Changing it changes what the organization's members hold in the project from the next request. |
| D4 | **Permission keys** follow the GU-118 convention and are added only with the code that enforces them: `projects.projects.create`, `read`, `update`, `delete` (module `projects`, resource `projects`). Issue keys come with the issues story. |
| D5 | **Who holds what:** `create` is held by the organization's Tenant Admin only (Jira: administrators create projects); an organization can grant it to another role. Viewer holds `read`. Member holds `read` only: as in Jira, only administrators change a project's details, access and people. Administrator holds `update` and `delete` too (through the level's Admin). Issue write keys come with the issues story and Member gets them there. |
| D6 | **The creator becomes the project's Administrator**, by an explicit role assignment (with a membership at the project). |
| D7 | **Key change keeps the old key as an alias**: old addresses open the project and show the current key (Jira keeps old project keys working). A key, current or old, is unique in the organization. |
| D8 | **Delete asks for the project's key** typed in the confirmation (Jira). The project's members, role assignments, implicit role and settings go with it. |
| D9 | **Projects list** is the children list of GU-116, so Limited and Open projects appear without a membership row, paged in the database. The sidebar's Projects shows the person's **recent** projects (opened in this browser, up to 5, like Jira) and **View all projects**. Starred projects and issue lists come with For you. |
| D10 | **The default role box** (GU-95) shows on the Roles page of an organization only. A default role is granted when someone signs in and joins an organization; a project is never joined that way. |
| D11 | **Settings** need nothing new: per-scope values (GU-91) already work at a project. |

## Requirements

### Requirement 1: The Project level

1. The level key is `project`, its parent is the organization, projects do not nest and do not inherit the organization's roles (as the Workspace level today).
2. A project has a name (required, unique among the organization's projects, case-insensitive), a key, a description (optional) and an access level.
3. The key is 2 to 10 letters and digits, starting with a letter, stored in capitals, unique in the organization (the existing rules and suggestion). Suggested from the name when creating.
4. `/api/projects` replaces `/api/workspaces`: list, get, create, update, delete, and the key suggestion. No route, label, code or type in the app says "workspace" afterwards, except in history entries (BUILD_PHASES.md, closed specs).

### Requirement 2: Create a project

1. **Create** is on the sidebar's Projects section and the gear's Projects page, and as the first screen of an organization with no projects ("Create your first project"). It asks for name, key (suggested, editable), description and access level (default Private).
2. It needs `projects.projects.create` at the organization. Without it the buttons are disabled with the reason, and the first screen says "No projects yet" with no button.
3. On success the creator is the project's Administrator and lands in the project's List page.
4. A taken name or key is refused with the field's error (`409`, the existing codes).

### Requirement 3: Roles in a project

1. The organization has Administrator, Member and Viewer for projects from its creation; an organization that exists already gets them at the next start (the seeder is idempotent, like the default roles).
2. Viewer holds `projects.projects.read`. Member holds the same. Administrator is the level's Admin.
3. Custom roles and policies for projects work on the existing Roles and Policies pages at the project and at the organization.
4. A role used as a project's implicit role cannot be deleted (GU-116 rule).

### Requirement 4: Access level

1. Private: only people with a role in the project open it. Limited: every member of the organization is a Viewer. Open: every member of the organization is a Member.
2. Tenant Admins open every project, private ones included.
3. Changing the level (project settings; needs `projects.projects.update`) applies from the next request: a Limited project becoming Private closes it to people with no explicit role.
4. The list shows each project's level; the project page shows it.

### Requirement 5: The project's page and settings

1. The project has an **actions menu** (next to its name) with **Project settings** and **Delete project**, each enabled by its permission.
2. Settings: **Details** (name, key, description), **Access** (the level), **People** (the members page, with roles, at the project), **Danger zone** (delete).
3. Changing the key shows what changes ("addresses with the old key keep working") and keeps the old key as an alias. The old key cannot be taken by another project.
4. Delete asks for the key; on success the person lands on Projects.

### Requirement 6: Projects list

1. The gear's **Projects** page lists the projects the person can open (name, key, access level, sorted, searchable, paged), including Limited and Open ones with no membership row. Tenant Admins see all.
2. The sidebar shows the five most recently opened projects (in this browser, per person) and **View all projects**.
3. A project the person can no longer open is skipped in the sidebar.

### Requirement 7: The default role box

1. The box shows on the Roles page of an organization (any scope whose level is the tenant level), and not at a project or System.

### Requirement 8: Tests and documentation

1. Unit and integration tests for the rename, the keys, the seeding, the aliases, delete, and the access levels (a Limited project readable by an organization member with no row; Private not; Open writable as Member; a level change takes effect on the next request).
2. Web unit tests (key rules, recent list, alias redirect) and Playwright specs for the walkthrough.
3. TESTING.md: the Workspace steps of Parts 7 to 11 are renamed; a new part for projects. ARCHITECTURE.md and BUILD_PHASES.md updated.

## Not in this story

- Issues, issue keys (`WEB-12`), boards, starred projects and For you.
- Creating child organizations (GU-121).
- Sub-projects.
