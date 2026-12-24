# Tasks: UI app shell (GU-165)

Requirements and design approved (2026-12-24, with D11: a project's settings in the sidebar only for those who may
change it, as Jira). One numbered task at a time, then stop for Rob's review. Branch: `ui/gu-165-shell`.

**Gap analysis (applied below):**
- The dev server must be restarted after a package change (GU-164 task 3: a stale optimized dependency answers 504
  and the app is blank). No package is added in this story; if one is, restart before e2e.
- `e2e/theme.spec.ts` opens the profile menu by `Profile`: it changes to `Account` in task 1.
- The helpers that open the profile menu (`Profile`) and switch organization (the profile menu's Switch organization)
  change in task 1; `openArea` keeps working until GU-166 (the gear keeps its name); its project branch changes in
  task 4 (`Project actions`).
- The location text stays until task 4, so `scopePath` keeps working through PR 1.
- The sidebar's Create project moves from a button below the list to the section's +: the helper `createProject`
  changes in task 3.
- `TenantPickerDialog` (the choice of organization after sign-in) stays as it is.
- The demo scripts (`demo/`) open menus by name; they are re-recorded after the epic (GU-161), not kept working now.

## PR 1: the top bar

- [x] 1. The top bar
  - [x] 1.1 `tokens.identityColors` and `ScopeAvatar` (initial, stable color by id, square or circle); contrast pairs in
        `theme.test.ts`
  - [x] 1.2 `TopBar` (toggle placeholder until task 3, product, switcher, Create, gear, account) used by `ShellLayout`;
        the location text kept for now
  - [x] 1.3 `OrganizationSwitcher` (design §4); the profile menu's Switch organization removed
  - [x] 1.4 `AccountMenu` replacing `ProfileMenu`, `ThemeChoice` in its own file (design §5)
  - [x] 1.5 Vitest: initials, the color choice; e2e helpers and `theme.spec.ts` for `Account` and the switcher
  - [x] 1.6 `tsc`, `eslint`, Vitest, e2e green; screenshots light and dark
  - **Stop: Rob reviews task 1.**
- [x] 2. The developer panel
  - [x] 2.1 `RequestLog` out of `RequestInspector` (its bottom drawer removed)
  - [x] 2.2 `DeveloperPanel` (dev only, lazy): the button with the request count, the right drawer with Requests,
        Setup, Diagnostics and Mailbox (design §7)
  - [x] 2.3 The gear's Developer section and the Requests button removed; `developerItems` moved
  - [x] 2.4 e2e: the panel opens with Requests and goes to Mailbox (`e2e/shell.spec.ts`, first part)
  - [x] 2.5 All suites green; a production build has no developer panel code (checked in the built files)
  - **Stop: Rob reviews task 2. Open PR 1.**

## PR 2: the sidebar and the project header

- [x] 3. The sidebar
  - [x] 3.1 `useSidebarState` (wide, narrow, phone; `pt-sidebar`; a bad value) and Ctrl [ / Cmd [ outside fields
  - [x] 3.2 `Sidebar`: For you, Recent, Starred with icons; expanded and collapsed (tooltips); the phone drawer; the top
        bar's toggle
  - [x] 3.3 `SidebarProjects`: +, ••• with View all projects, the recent projects with their ••• and Project settings
        (D11), View all projects with its count; no Find a project box
  - [x] 3.4 Vitest: the sidebar rule and the shortcut's field check; the helper `createProject` for the +
  - [x] 3.5 e2e (`shell.spec.ts`): collapse with the toggle and Ctrl [, kept after a reload; the phone drawer; Project
        settings for an admin, no ••• for a member
  - [x] 3.6 All suites green
  - **Stop: Rob reviews task 3.**
- [x] 4. The project header and where am I
  - [x] 4.1 `ProjectHeader`: breadcrumb, avatar, name, key, ••• Project actions, the Issues tab (design §9)
  - [x] 4.2 The top bar's location text removed; `expectWhere` replaces `scopePath` at its 31 call sites; `openArea`'s
        project branch and `scoped-access.spec.ts` for `Project actions`
  - [x] 4.3 e2e (`shell.spec.ts`): the breadcrumb and the Issues tab; on an organization's own host (`addresses.spec.ts`
        11.5) the Issues tab and the project's sidebar link are the current ones (route paths compared with
        `canonicalPathname`; the sidebar's current link has `aria-current="page"`)
  - [x] 4.4 All suites green; screenshots in both schemes, wide, collapsed and phone
  - **Stop: Rob reviews task 4. Open PR 2.**
