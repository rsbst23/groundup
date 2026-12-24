# UI modernization (GU-163): navigation and design

## Decided (Rob, 2026-12-23)

- **The look: option A, Clean**, in light and dark, with a theme switch (Light, Dark, System) people can use, and
  that a demo can show.
- **The organization of things: Jira's.** Project Tracker is a Jira-like product, so when in doubt, do what Jira does:
  where things are, how they are grouped, how a flow goes, what things are called.
- **Built on MUI** with a new theme and our own layout components; no other component library.
- **Inter** (`@fontsource-variable/inter`, self-hosted) replaces Roboto. **Lucide** icons (`lucide-react`) replace
  `@mui/icons-material`.
- **Desktop first:** below about 1100px the sidebar collapses to icons; on a phone it is a drawer.
- **Signed out, straight to Keycloak's sign-in** (in our theme), as Jira; a small `/sign-in` page for what Keycloak
  cannot show; `/session` becomes Profile and sessions; its debug details move to the developer panel.
- **The gear has three entries** (Personal settings, Organization settings, System administration); each area's pages
  are in its own menu.
- **Quick search** (the top bar's search, `/` and Ctrl K) is part of this epic.
- **The rule going forward:** `.kiro/steering/ui-design.md`, with the theme file as the single source of the values.

Mockups: `mockups/png/` (made by `mockups/build.mjs`). `chosen-*` is the design: option A's look with Jira's layout.
`option-a` to `option-d` are the four looks Rob chose from.

| Screen | Shows |
|---|---|
| `chosen-1-issues-light` | A project's issues: the top bar, the sidebar, the project header with its tabs |
| `chosen-2-issues-dark` | The same page in the dark theme |
| `chosen-3-settings-menu` | The settings gear: Personal settings, Organization settings, System administration |
| `chosen-4-account-menu` | The account menu: profile, the theme switch, switching organization, sign out |
| `chosen-5-project-menu` | A project's ••• menu in the sidebar: Star project, Project settings |
| `chosen-6-organization-settings` | Organization settings › Members: the settings area and its grouped menu |

## What is wrong with the navigation today

1. **One gear menu holds three different worlds.** Organization administration, System administration and the
   developer tools share one dropdown, each a flat list of up to ten links, and each link drops you on a page with the
   work sidebar still beside it.
2. **The Session page does four jobs.** It is the signed-out home page, the sign-in page, the place to create
   organizations, and a debug page (token times, user id, scope).
3. **Switching organization is hidden** in the profile menu.
4. **A project's pages are in two places.** Its issues are in the sidebar; its settings are in the gear.
5. **Developer tools sit in the product's top bar** (Requests) and in the gear (Setup, Diagnostics, Mailbox).
6. **No search.**

## The navigation (Jira's, in option A's look)

As in Jira ([What is the new navigation in Jira?](https://support.atlassian.com/jira-software-cloud/docs/what-is-the-new-navigation-in-jira/)):
the sidebar is for moving around your work, the top bar for search, Create and the utility menus, and administration
lives in settings areas of its own.

**Top bar**
- **Left:** collapse the sidebar (also Ctrl [), and the organization: its logo and name, with a menu to switch
  organization (as Jira's site switcher).
- **Center:** **Search** issues, projects and pages (`/` or Ctrl K), and **+ Create** (an issue; a project from the
  Projects menu).
- **Right:** the **settings gear** and the **account menu**.

**Settings gear** (as Jira's ⚙): a few entries, each opening a settings area; the pages are in the area's own menu,
not in the gear (Rob, 2026-12-24).
- **Personal settings** (Profile and sessions).
- **Organization settings** (Acme), for people who may open any of its pages.
- **System administration**, System Admins only.

**Account menu** (the avatar): name and email, Profile and sessions, **Theme** (Light, Dark, System), **Switch
organization** (your other organizations, Create an organization), Sign out.

**Sidebar** (as Jira's): For you (with a count of what is assigned to you), Recent, Starred, then **Projects**: the
ones you opened last, + to create one, View all projects. Each project has a ••• menu: Star project, Project
settings. Collapse sidebar at the bottom.

**A project** (as Jira's space): a header with its icon, name, key, star and ••• menu, and **tabs** for its views.
Today it has one, Issues; a board or a summary would be more tabs.

**Settings areas** (as Jira's settings pages): the sidebar is replaced by the area's own grouped menu, with **Back
to Acme** (or Back to Website) at the top. The top bar stays.

Organization settings:

| Group | Pages |
|---|---|
| Organization | General (name, address), Sign-in (enterprise only), Projects |
| People | Members, Invitations, Join links (standard only), Access (child organizations only) |
| Access control | Roles, Policies |
| Configuration | Settings |
| Activity | Audit log, Events |

Project settings (from a project's •••): Details, Areas, Members, Access, Roles, Policies, Settings.

System administration (System Admins only, from the gear), marked so it is never mistaken for an organization's
settings: Organizations, Members, Roles, Policies, Settings, Setting definitions, Sign-in keys, Audit log, Events.

Personal settings: Profile and sessions (today's Session page, without its debug details).

**Signed out** (as Jira, which sends people to Atlassian's login page; Rob, 2026-12-24): straight to the identity
provider's sign-in page (Keycloak, in our theme), whose Register link is Create an account. A small `/sign-in` page
only for what Keycloak cannot show: You are signed out, sign-in errors, Sign in with a different account. After a
first sign-in with no organization: a short "Create your organization" step (standard, or enterprise when allowed, or
wait for an invitation). The invitation and join pages stay, in the new look.

**Developer tools** (dev server only): a small floating button that opens a panel with Requests, Setup, Diagnostics,
Mailbox and the session's details.

Every page keeps its address, so links and bookmarks keep working: `/acme/projects/WEB/issues`,
`/acme/admin/members` (shown as Organization settings › Members).

## The four looks Rob chose from

| | Look | Feels like | Density |
|---|---|---|---|
| **A: Clean (chosen)** | Light, grey sidebar, indigo accent, thin borders | Linear, Height | Compact (13px text, 38px rows) |
| B: Midnight | Dark first, violet accent | Vercel, Linear dark | Compact |
| C: Friendly | Warm off-white, rounder, larger text, teal accent | Notion, Asana | Roomy (14px, 46px rows) |
| D: Enterprise | Navy sidebar, blue accent, tabs on the project header | Atlassian, Microsoft Fluent | Medium (13.5px, 42px rows) |

## The stories

1. **Design foundation (GU-164):** the theme (light and dark), Inter, Lucide, the steering file.
2. **App shell (GU-165):** the top bar, the sidebar, the gear and account menus, the project header and tabs, the developer
   panel.
3. **Settings areas (GU-166):** Organization settings, Project settings, System administration, Personal settings (with GU-162).
4. **Signed out and first run (GU-167):** the sign-in page, Create your organization, the invitation and join pages.
5. **Pages (GU-168):** lists, the issue page, For you, Recent and Starred, dialogs and forms.
6. **Quick search (GU-169):** the top bar's search, with `/` and Ctrl K.
7. **Recent and Starred (GU-122):** the sidebar's Recent and Starred pages and the star buttons (joined the epic,
   2026-12-24).

Order: GU-164 (done), GU-165, GU-166, GU-169, GU-122, GU-167, GU-168.
