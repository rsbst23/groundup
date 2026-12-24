# Design: UI app shell (GU-165)

Requirements: `requirements.md` in this folder (approved by Rob, 2026-12-24). The rules: `.kiro/steering/ui-design.md`.

**Added in the design discussion (Rob, 2026-12-24): D11.** A project's ••• in the sidebar shows **Project settings**
only to people who may change the project, as Jira shows a space's settings only to its admins ("As a space admin,
here's where you can find space settings": next to the space's name in the sidebar, More actions, Space settings).
"May change the project" is `projects.projects.update` in the project, or `auth.scopes.delegate` in the organization,
the rule `useCanInProject` already applies for the Create dialog. Until GU-122 adds Star project, a project whose ••• would
be empty has no •••.

## 1. Where things go

```
src/features/shell/
  ShellLayout.tsx          the frame: top bar, sidebar (permanent, collapsed or a drawer), main; Ctrl [ (rewritten)
  TopBar.tsx               the top bar's contents, left to right (new)
  OrganizationSwitcher.tsx the top-left switcher (new; replaces Switch organization in the profile menu)
  AccountMenu.tsx          the account menu (replaces ProfileMenu.tsx)
  ThemeChoice.tsx          Light, Dark, System (moved out of ProfileMenu, unchanged)
  GearMenu.tsx             without the Developer section
  DeveloperPanel.tsx       dev only: the button, its badge and the side panel (new; loaded only in dev)
  Sidebar.tsx              For you, Recent, Starred, Projects; expanded and collapsed (rewritten)
  SidebarProjects.tsx      the Projects section: +, •••, the recent projects with their ••• (new)
  useSidebarState.ts       collapsed or expanded, kept in the browser; narrow and phone widths (new)
  ProjectHeader.tsx        breadcrumb, icon, name, key, ••• Project actions, tabs (rewritten)
  ScopeAvatar.tsx          a scope's initial in a colored square (organizations, projects) or circle (people) (new)
  shellLinks.ts            developerItems moves to DeveloperPanel
src/components/
  RequestInspector.tsx     split: RequestLog (the list) used by the panel's Requests tab; the bottom drawer goes
src/theme/tokens.ts        identityColors: the avatars' colors
```

## 2. The frame (ShellLayout)

- `AppBar position="fixed"` with `TopBar`; then a `Box` row: the sidebar, and `main`. As today, the sidebar exists
  only in an organization (not in System, not signed out).
- **Widths:** expanded 240px, collapsed 56px (icons only). The main area's left margin follows, with a 150ms width
  transition (off under reduced motion).
- **Three modes** (`useSidebarState`):
  - *Wide* (≥ 1100px): expanded or collapsed, the person's choice.
  - *Narrow* (600 to 1099px): starts collapsed; the person may expand it (kept).
  - *Phone* (< 600px): no permanent sidebar; the toggle opens it as a temporary `Drawer` over the page, closed by a
    choice, Escape or a click outside.
- **The choice** is kept in local storage (`pt-sidebar`: `expanded` or `collapsed`). With nothing stored, wide starts
  expanded and narrow collapsed. A bad stored value counts as nothing stored.
- **Ctrl [** (Cmd [ on a Mac) toggles the sidebar (on a phone, opens or closes the drawer), unless the focus is in an
  input, a text area, a select or editable content, where the key belongs to the field.
- Media queries use the theme's breakpoints (`sm` = 600) and a 1100px query; `useMediaQuery` with `noSsr`.

## 3. The top bar (TopBar)

Left to right, in one `Toolbar` (56px):

| Item | Element | Name (for tests and screen readers) |
|---|---|---|
| Sidebar toggle (only with a sidebar) | `IconButton`, Lucide `PanelLeft` | `Collapse sidebar` / `Expand sidebar` (phone: `Open sidebar`), `aria-expanded` |
| Product | `Link` "Project Tracker" (`subtitle1`, 600), as today | — |
| Organization switcher | §4 | `Organization: Acme` / `Organization: System` / `Organization: none` |
| + Create | `Button` contained, small, as today (an issue; disabled outside an organization with the tooltip) | `Create` |
| (spacer) | | |
| Developer tools (dev only) | §7 | `Developer tools` |
| Settings gear | `GearMenu`, as today without Developer | `Administration` |
| Account | §5 | `Account` |

The location text (`Current scope`) is removed **in PR 2**, together with the project header's breadcrumb, so the
e2e helper that reads it is replaced in one step (§10).

## 4. The organization switcher

- A `Button` (text style, `text.primary`): `ScopeAvatar` (the organization's initial), the name (`subtitle2`), and a
  `ChevronDown`. In System: a neutral avatar and **System**. With no organization: **No organization**.
- Its `Menu` (`aria-label` `Organizations`):
  - one `menuitemradio` per organization from `useSession().tenants`, `aria-checked` on the current one
    (`useShellScopes().organization`), with its avatar; an enterprise one has the secondary text **Its own address**.
    The link is `organizationLink(tenant, location, getHostSlug())` as today: another host is a page load, this host's
    a router navigation;
  - for a System Admin, **System** (`/system/admin/members`, as today's System entry point);
  - a divider, then **Create an organization** (`/session` until GU-167).
- The profile menu's Switch organization section goes (D2).

## 5. The account menu (AccountMenu, replacing ProfileMenu)

- An `IconButton` with the person's initials in a `ScopeAvatar` circle (`aria-label` `Account`). Initials: the first
  letters of the first two words of the display name, else of the email's local part.
- `Menu` (`aria-label` `Account`): a header (name, and email in `text.secondary`, not clickable); **Profile and
  sessions** (`/session`); a divider; `ThemeChoice` (as GU-164); a divider; **Sign out** with the secondary text
  "This app and the Keycloak session", as today.
- Signed out: the **Sign in** button, as today.
- `e2e/theme.spec.ts` opens `Account` instead of `Profile`.

## 6. The gear

Unchanged but for the Developer section, which is removed (its three links move to the panel). The button stays
`Administration` and the menu `Administration`, so `openArea` keeps working; GU-166 changes both.

## 7. The developer panel (DeveloperPanel, dev only)

- `TopBar` renders it through `import.meta.env.DEV ? lazy(() => import('./DeveloperPanel')) : null`, as `__root.tsx`
  loads the router and query devtools, so a production build has no code for it.
- The button: `IconButton` (Lucide `Wrench`, `iconSize.toolbar`), `aria-label` `Developer tools`, with a `Badge` of the
  recorded requests (`useInspectorEntries().length`, max 99), as today's Requests button.
- The panel: a right `Drawer`, 640px wide (the full width on a phone), titled **Developer tools**, with `Tabs`:
  - **Requests**: `RequestLog`, today's list of calls with headers and bodies (secrets masked when recorded), and its
    Clear button;
  - **Setup**, **Diagnostics**, **Mailbox**: link tabs to `/wizard`, `/diagnostics`, `/mailbox`; choosing one goes there
    and closes the panel.
- `RequestInspector`'s bottom drawer goes; its contents become `RequestLog`. The top bar's Requests button goes.

## 8. The sidebar

- A `List component="nav"` named `Work` (as today), in `background.sidebar`, with `ListItemButton`s (radius 6, selected
  as the theme styles it) and Lucide icons at `iconSize.inline`:
  - **For you** (`Inbox`), **Recent** (`Clock`), **Starred** (`Star`): links as today; the current page selected.
  - **Projects** (`SidebarProjects`):
    - a section row: the label **Projects** (`overline`), then **+** (`IconButton`, `aria-label` `Create project`,
      shown when today's `CreateProjectButton` would be enabled; opens the same Create project dialog) and **•••**
      (`aria-label` `More project options`, a menu named `Projects` with **View all projects**);
    - the recent projects, as today (`useRecentProjects`, else the first five): `ScopeAvatar` with the project's
      initial, the name, and the current project selected. Each row's **•••** (`aria-label` `Actions for Website`)
      appears on hover and focus, and only where it has something (D11): **Project settings**, the project's
      `admin/project` page, shown when `useCanInProject(project.id, organization, ProjectsUpdate)` is true;
    - **View all projects** with its count, as today.
  - No Find a project box (D5).
- **Collapsed:** the same items as icons, with the label in a `Tooltip` (placement right) and as the `aria-label`; the
  section row shows only +; projects show their avatars.
- `useCanInProject` loads each listed project's session once (at most five, cached by React Query, as the Create dialog
  does). While it loads, the row has no •••. A recent project is asked about only once it is known to exist (its own
  load succeeded), so a just-deleted one is never asked about (found by `projects.spec` 13.7).
- The e2e helpers that used the Find a project box (`searchAndEnterScope`, `implicit-access`'s `expectFound`) use the
  Projects page's search.

## 9. The project header

- A `Breadcrumbs` (`aria-label` `Breadcrumb`): **Projects** (the organization's All projects) › the project's name.
- A row: `ScopeAvatar` (28px), the name as `h5 component="h1"`, the key (`aria-label` `Project key`, as today), and a
  **•••** `IconButton` (`aria-label` `Project actions`) with today's menu (`aria-label` `Project actions`): the
  project's settings pages (enabled by permission with the reason) and Delete project.
- `Tabs` (`aria-label` `Project views`): **Issues**, a link tab to the project's `issues` page, selected there. The
  header has a bottom divider.
- No star (D4).
- Selected states (the Issues tab, the sidebar's current link) compare route paths. On an organization's own host the
  current route has the host placeholder (`/-/projects/WEB/issues`) while a link's route has the slug
  (`/acme/projects/WEB/issues`), so the current one goes through `canonicalPathname` first. The sidebar's current link
  also has `aria-current="page"`.
- It still records the project as recently opened, as today.

## 10. Where am I: the e2e helper

Today `scopePath(page)` reads the top bar's `Current scope` text ("Acme › Website", "System"), in 31 places. From PR 2:
- the organization is the switcher's name (`Organization: Acme`, `Organization: System`);
- the project is the breadcrumb's last item.
`scopePath` is replaced by `expectWhere(page, { organization, project? })`, which checks the switcher's name and, when
a project is given, the breadcrumb (and, when none is given, that there is no project breadcrumb). The 31 call sites
change to it (mechanically: `toHaveText('A › B')` becomes `{ organization: 'A', project: 'B' }`). `openArea`'s project
branch opens `Project actions` instead of `Project settings`, and `scoped-access.spec.ts` line 148 the same.

## 11. Avatars (ScopeAvatar, tokens.identityColors)

- `identityColors` in `tokens.ts`: eight colors for avatars, each with white text at 4.5:1 or more (checked in
  `theme.test.ts`): `#4f46e5`, `#1d4ed8`, `#0369a1`, `#0f766e`, `#15803d`, `#b45309`, `#be123c`, `#7c3aed`, and
  `#52525b` for System.
- A scope's color is chosen by its id (a stable hash), so it stays the same across renames and on every page; the
  letter is the first letter of its name, drawn by CSS (`::before`) so it is no part of the surrounding text (a link
  reads "Website", not "WWebsite"). Squares (radius 6) for organizations and projects; circles for people.
- The same colors in both schemes (white text on them passes in both).

## 12. Tests

- **Vitest:** `useSidebarState`'s rule (stored value, no value wide and narrow, a bad value), the shortcut's "not in a
  field" check, the initials and the color choice (stable, in range), `identityColors` contrast.
- **e2e:**
  - `e2e/shell.spec.ts` (new): the switcher lists the person's organizations and switches; Create an organization goes
    to the Session page; the account menu has Profile and sessions, Theme and Sign out and no organization switch;
    the developer panel opens with Requests and goes to Mailbox; the sidebar collapses with the toggle and with
    Ctrl [ and stays collapsed after a reload; at a phone width the toggle opens a drawer; a project's ••• in the
    sidebar has Project settings for its admin and no ••• for a member who may not change it; the project header has
    the breadcrumb and the Issues tab.
  - The helpers: the profile menu becomes `Account`; switching organization uses the switcher; the sidebar's Create
    project is the + button; `scopePath` becomes `expectWhere` (PR 2).
- All suites green after each PR; screenshots in both schemes, wide, collapsed and phone, with each PR.

## 13. Task groups and PRs

1. **The top bar:** `TopBar`, `ScopeAvatar` and `identityColors`, `OrganizationSwitcher`, `AccountMenu` and
   `ThemeChoice`, the helpers for the account menu and switching.
2. **The developer panel:** `DeveloperPanel`, `RequestLog`, the gear without Developer, the Requests button gone. PR 1
   = groups 1 and 2.
3. **The sidebar:** `Sidebar`, `SidebarProjects` (D11), `useSidebarState`, the collapsed and phone modes, Ctrl [.
4. **The project header and where am I:** `ProjectHeader`, the location text removed, `expectWhere` and its 31 call
   sites, `openArea`'s project branch, `e2e/shell.spec.ts`, screenshots. PR 2 = groups 3 and 4.
