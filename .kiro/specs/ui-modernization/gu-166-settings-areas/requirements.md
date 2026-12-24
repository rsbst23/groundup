# Requirements: settings areas (GU-166)

The third story of the UI modernization (GU-163, `../README.md`; the rules in `.kiro/steering/ui-design.md`). It moves
administration out of the gear into settings areas of its own, as Jira's settings pages: each area has a grouped menu
in place of the sidebar, and the gear has one entry per area. It includes GU-162 (no Join links in an enterprise
organization). Quick search (GU-169), Recent and Starred (GU-122), the sign-in pages (GU-167) and the pages' content
(GU-168) come after.

**Today** (`src/features/shell/`, after GU-165):
- **The gear** (`GearMenu`, button `Administration`): a grouped list with an **Organization: {name}** section (every
  organization page, disabled with the missing permission when the person may not open it) and a **System** section
  (System Admins only). The pages come from `shellLinks.ts` (`organizationItems`, `systemItems`).
- **A project's settings** are in the project header's **••• Project actions** menu (every settings page, enabled by
  permission, and Delete project) and, for people who may change the project (D11 of GU-165), in the sidebar's ••• as
  **Project settings** (the Details page).
- **Administration pages** show the organization's work sidebar (in an organization) or no sidebar (System).
- **`/session`** (the account menu's Profile and sessions) mixes the sign-in landing, the person's organizations,
  Create an organization, and the session's debug details.
- **Join links** shows in an enterprise organization's menu, though the API refuses join links there (GU-162).

## Decisions (backlog review with Rob, 2026-12-24)

| # | Decision |
|---|---|
| Q1 | **No General page.** Nothing can rename an organization today (no API). That is a story of its own, GU-170. |
| Q2 | **Pages a person may not open are left out** of the area menus, as Jira's. A gear entry shows only when at least one of its pages opens. Opening such a page by its address still says why. |
| Q3 | **The project menus, as Jira's:** the header's ••• has Project settings and Delete project; the sidebar's ••• has Project settings. |
| Q4 | **Personal settings** is `/session` (address unchanged) shown as Personal settings › Profile. Its debug details move to the developer panel as a **Session** tab. The sign-in landing and the organization parts stay on the page for GU-167. |
| Q5 | **System administration looks different:** a colored band with a shield icon and the label at the top of its menu, from a new theme color checked in both schemes. |
| Q6 | **Back:** Organization settings → **Back to {organization}** (its For you). Project settings → **Back to {project}** (its Issues). System administration → **Back to your work** (For you of the last organization). |
| Q7 | **Phones:** the area menu is in the same drawer the sidebar uses. |
| Q8 | **Two PRs:** (1) the settings layout, Organization settings, Project settings and GU-162, with the gear's Organization part as one entry; (2) System administration, Personal settings, the developer panel's Session tab and the gear's final three entries. |
| Q9 | **Organization settings is for administrators**, as Jira's: the gear shows it only to people who may open at least one of its pages that needs a permission (Members, Invitations, Join links, Access, Sign-in, Roles, Policies, Audit log, Events). Projects and Settings, which every member may open, do not count; members without any such page reach their projects from the sidebar and All projects, and the Settings page by its address. |

## Requirements

### Requirement 1: The settings layout

1. Every administration page (`/{org}/admin/…`, `/{org}/projects/{KEY}/admin/…`, `/system/admin/…`, and `/session`)
   shows its area's **settings menu** where the sidebar is. The top bar stays as it is.
2. The menu has, from top to bottom: **Back to …** (Requirement 7), the area's title (Organization settings, Project
   settings, System administration, Personal settings) with the organization's or project's name under it, then the
   area's pages in **groups**, each with a heading.
3. The current page's entry is selected (and has `aria-current="page"`), also on its detail pages (a role's page
   selects **Roles**, a setting's page **Settings**, a member's permissions page **Members**). On an organization's own
   host too.
4. The menu is a `navigation` named after its area (for example `Organization settings`). Its groups are lists with
   their heading as the name.
5. It collapses and opens as the sidebar does (the top bar's toggle, Ctrl [ / Cmd [, the same remembered choice), and
   on a phone it is the drawer the toggle opens (Q7). Collapsed, the entries are icons with tooltips.
6. It uses `background.sidebar` and works in both color schemes.
7. The pages, their addresses and their content are unchanged.

### Requirement 2: Organization settings

1. Groups and pages, in this order (only the pages the person may open, Q2):

   | Group | Pages |
   |---|---|
   | Organization | Sign-in (enterprise organizations only), Projects |
   | People | Members, Invitations, Join links (standard organizations only), Access (child organizations only) |
   | Access control | Roles, Policies |
   | Configuration | Settings |
   | Activity | Audit log, Events |

2. A page opens for a person by the same permissions as today's gear items (`shellLinks.ts`), read in the
   organization's scope whatever page is open.
3. Opening Organization settings (from the gear) goes to the first page in this order the person may open.
   The gear shows the entry only by Q9's rule.
4. Back to {organization} goes to its For you page.

### Requirement 3: Project settings

1. Pages, in this order (only those the person may open): **Details**, **Areas**, **Members**, **Access** (only where
   the parent can give its members a role, as today), **Roles**, **Policies**, **Settings**. One group, without a
   heading, as Jira's project settings.
2. The project header's **••• Project actions** has **Project settings** (shown by the same rule as the sidebar's, D11
   of GU-165: `projects.projects.update` in the project or `auth.scopes.delegate` in the organization) and **Delete
   project** (as today: enabled by `projects.projects.delete`, with the reason when not).
3. The sidebar's ••• **Project settings** stays as GU-165 made it.
4. Project settings opens on the first page the person may open (Details for everyone who sees the entry).
5. The project's header (breadcrumb, name, key, tabs) is not shown on its settings pages; the menu's title says which
   project. Back to {project} goes to its Issues.

### Requirement 4: System administration (PR 2)

1. For System Admins only. Pages, in groups: **Organizations** (Organizations); **People and access** (Members, Roles,
   Policies); **Configuration** (Settings, **Setting definitions**, Sign-in keys); **Activity** (Audit log, Events).
2. "Settings definitions" is renamed **Setting definitions** everywhere it shows (menu, page title).
3. The top of its menu is a colored band with a shield icon and the label **System administration** (Q5). Its color
   is a new theme color (`tokens.ts`, both schemes), with its contrast pairs in `theme.test.ts` (4.5:1 for the label).
4. Back to your work goes to the For you page of the organization the person was last in (the one the switcher would
   open), or `/` when there is none.

### Requirement 5: Personal settings (PR 2)

1. `/session` is shown in the settings layout as **Personal settings**, with one page, **Profile**. Its address is
   unchanged; the account menu's **Profile and sessions** still goes there.
2. The session's debug details (`SessionDetails`) move to the developer panel as a **Session** tab (dev server only).
3. The sign-in landing, the organizations and Create an organization stay on the page as they are today (GU-167
   redesigns them).
4. Back to your work as in System administration.

### Requirement 6: The gear

1. **PR 1:** the gear's Organization section becomes one entry, **Organization settings**, which opens the area
   (Requirement 2.3). The System section stays a list until PR 2.
2. **PR 2:** the gear has three entries, as Jira's: **Personal settings**, **Organization settings** (in an
   organization, by Q9's rule) and **System administration** (System Admins
   only). Its button is named **Settings**, as Jira's.
3. Every entry is a link (it keeps the address, opens in a new tab with a middle click).

### Requirement 7: Join links in an enterprise organization (GU-162)

1. An enterprise organization's Organization settings has no Join links (Requirement 2.1).
2. The Join links page opened by its address in an enterprise organization says that join links are not available in
   an enterprise organization and how people join it instead (invitations, or the company's sign-in), with no error
   and no list.
3. The stale comment in `JoinLinkService` ("refused for enterprise tenants until GU-69") is removed: the refusal is
   permanent by design.

### Requirement 8: Accessibility and tests

1. Every menu, group and entry has a name a test can find; Back is a link named after where it goes.
2. The e2e helper `openArea` opens pages through the areas (the gear's entry, then the area's menu; a project's
   through Project actions › Project settings); the specs that read the gear's lists change to the areas' menus.
3. Vitest: the menus' contents for an enterprise, a standard and a child organization (GU-162's acceptance included),
   for a person with only some permissions, and for a project with and without its Access page; the first page an
   area opens on.
4. e2e: a Tenant Admin's Organization settings (groups, Back, a detail page's selection); a member with only some
   permissions sees only those pages; Ada's Organization settings in Acme has no Join links and its page says why
   (GU-162); Project settings from the header and the sidebar; System administration (PR 2); Personal settings and the
   developer panel's Session tab (PR 2).
5. All suites pass; screenshots of each area in both schemes, wide, collapsed and on a phone, for each PR.

## Not in this story

- Renaming an organization and its General page (GU-170).
- The demo videos' scripts (GU-171).
- The search box (GU-169); Recent, Starred and the star buttons (GU-122); the sign-in page and Create your
  organization (GU-167); the pages' content (GU-168).
