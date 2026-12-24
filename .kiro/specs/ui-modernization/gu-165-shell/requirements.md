# Requirements: UI app shell (GU-165)

The second story of the UI modernization (GU-163, `../README.md`; the rules in `.kiro/steering/ui-design.md`). It
rebuilds the frame around every page, the top bar, the sidebar and a project's header, in option A's look and with
Jira's organization. The settings areas (GU-166), quick search (GU-169), Recent and Starred (GU-122), the sign-in pages
(GU-167) and the pages themselves (GU-168) come after.

**Today** (`src/features/shell/`):
- **Top bar** (`ShellLayout`): "Project Tracker" (to the organization's For you), **+ Create** (an issue; disabled with
  a reason outside an organization), the location as text (`Current scope`: "Acme › Website", or "System"), the
  **gear** (`GearMenu`: Organization, System and Developer sections), the **profile menu** (`ProfileMenu`: name and
  email, Switch organization, Theme, Session, Sign out), and a **Requests** button (the request inspector, for
  testing).
- **Sidebar** (`Sidebar`, only in an organization): For you, Recent, Starred, Projects with a **Find a project** box,
  the recently opened projects, View all projects and Create project.
- **Project header** (`ProjectHeader`): name, key, and **••• Project settings** (the project's settings pages and
  Delete project).
- Recent and Starred are placeholder pages (GU-122).

## Decisions (backlog review with Rob, 2026-12-24)

| # | Decision |
|---|---|
| D1 | The gear keeps its grouped lists in this story (restyled, without the Developer section). It becomes three entries (Personal settings, Organization settings, System administration) in GU-166, when the settings areas have their own menus, so no page is ever out of reach. |
| D2 | **One organization switcher, top-left**, where Jira puts site and app switching: your organizations (an enterprise one on its own address), Create an organization. The account menu does not switch organizations. |
| D3 | **No search box until GU-169**: no control that does nothing. GU-169 comes right after GU-166. |
| D4 | **GU-122 joins the epic.** Until then the star buttons are hidden; the sidebar's Recent and Starred links stay. |
| D5 | **The sidebar's Projects section as Jira's:** recent projects, + to create one, ••• with View all projects, and ••• on each project with Project settings. No Find a project box. |
| D6 | **The developer panel** is a dev-only icon button in the top bar, with the request count, opening a side panel with tabs: Requests, Setup, Diagnostics, Mailbox. |
| D7 | **System pages** have no work sidebar, as today; the switcher shows System. |
| D8 | **Narrow screens:** below about 1100px the sidebar collapses to icons; on a phone it is a drawer; Ctrl [ collapses it at any width. |
| D9 | **+ Create** creates an issue, as Jira's and as today. |
| D10 | Two PRs: the top bar, then the sidebar and the project header. |

## Requirements

### Requirement 1: The top bar

1. From left to right: the **sidebar toggle** (where there is a sidebar), the **organization switcher**, **+ Create**
   (as today: an issue; disabled with its reason outside an organization), then on the right the **developer panel**
   button (dev server only), the **settings gear** and the **account menu**.
2. It uses the theme's surface and divider (as GU-164 made it), 52 to 56px high, and stays fixed above the page.
3. The product name ("Project Tracker") stays visible next to the switcher, as Jira shows its product, and goes to
   the organization's For you (or `/` without one), as today.
4. The top bar no longer shows the location as text: the switcher says which organization, and a project's header
   says which project (Requirement 6).

### Requirement 2: The organization switcher

1. A button with the organization's initial (in a colored square) and its name, and a chevron; in System it shows
   **System**; signed in with no organization, **No organization**.
2. Its menu lists the person's organizations, the current one checked; an enterprise organization is marked
   **Its own address** and opens there (a page load), the others on this address, as today's Switch organization does
   (`organizationLink`).
3. Below the list, **Create an organization**, which opens where organizations are created today (the Session page's
   sections, until GU-167 gives them their own step).
4. A System Admin also sees **System** in the list, which opens System's pages.
5. Keyboard and screen reader: a `button` named after its organization (for example `Organization: Acme`) opening a
   `menu` named `Organizations`; the current one is `menuitemradio` with `aria-checked`.

### Requirement 3: The account menu

1. A button with the person's initials in a colored circle (`aria-label` `Account`), opening a menu with: the name and
   email; **Profile and sessions** (today's Session page); **Theme** with Light, Dark and System (unchanged from
   GU-164); **Sign out** (this app and the Keycloak session, as today).
2. No Switch organization (D2).
3. Signed out, the button is **Sign in**, as today.

### Requirement 4: The settings gear

1. The same sections as today for Organization and System (the pages, enabled by permission with the reason when not),
   restyled in the new menu look; the **Developer** section is removed (Requirement 5).
2. Its button keeps the name `Administration`, so the helpers keep working until GU-166 changes the gear.

### Requirement 5: The developer panel (dev server only)

1. Only while running the dev server (`import.meta.env.DEV`); a production build has neither the button nor the code
   path to it.
2. An icon button in the top bar (`aria-label` `Developer tools`) with a badge counting the recorded requests, as the
   Requests button shows today.
3. It opens a side panel with tabs: **Requests** (today's request inspector), **Setup**, **Diagnostics** and
   **Mailbox** (links to today's pages, which open in the main area and close the panel).
4. The top bar's Requests button and the gear's Developer section are removed.

### Requirement 6: A project's header

1. On every page of a project: a breadcrumb **Projects › {project}** (Projects goes to All projects), then the
   project's icon (its initial in a colored square), its name (the page's `h1`), its key, and a **•••** button
   (`aria-label` `Project actions`) with today's menu: the project's settings pages (enabled by permission with the
   reason) and Delete project.
2. Under it, **tabs** for the project's views: **Issues** today. The tab of the current view is selected; a tab is a
   link (it keeps the address).
3. No star button until GU-122 (D4).

### Requirement 7: The sidebar

1. In an organization (not in System, D7): **For you**, **Recent**, **Starred**, then **Projects**.
2. Projects, as Jira's: a section label with **+** (create a project; shown only to people who may, as Create project
   is today) and **•••** (a menu with **View all projects**); then the recently opened projects (as today: the person's
   last five, or the first five they can open), the current one highlighted; each project has a **•••** on hover or
   focus with **Project settings** (the project's Details page). **View all projects** also stays as the last link.
3. No Find a project box (D5).
4. Every item has an icon (Lucide) and a label; the current page's item is selected.
5. **Collapsing** (D8): a toggle in the top bar and Ctrl [ (and Cmd [ on a Mac) collapse it to a column of icons, with
   tooltips; the choice is kept in the browser. Below about 1100px it starts collapsed. On a phone (below about 600px)
   it is a drawer that the toggle opens over the page.
6. The sidebar uses `background.sidebar`, and works in both color schemes.

### Requirement 8: Accessibility and tests

1. The top bar is a `banner`, the sidebar a `navigation` named `Work` (as today), the page `main`.
2. Every button has a name a test can find; menus are named.
3. The e2e helpers change with the menus: `openArea` (unchanged until GU-166, the gear keeps its name), `scopePath`
   (reads the switcher and the project's breadcrumb), the organization switch, the profile menu (now the account
   menu), the sidebar's Projects (no Find a project box) and Create project (the sidebar's +).
4. All suites pass; screenshots of the shell in both schemes, wide and collapsed, and on a phone width, for each PR.

## Not in this story

- The settings areas and the three-entry gear (GU-166).
- The search box (GU-169).
- Recent, Starred and the star buttons (GU-122).
- The sign-in page and Create your organization (GU-167).
- The pages' content (GU-168).
