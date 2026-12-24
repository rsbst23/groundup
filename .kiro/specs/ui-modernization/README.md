# UI modernization (GU-163): navigation and design options

Mockups: `mockups/png/` (open the PNGs), made from `mockups/html/` by `mockups/build.mjs`. Every option shows the
same two screens with the same data: a project's issues (the app) and Organization settings › Members (the settings
area). The options differ only in look; the navigation below is the same in all of them.

## What is wrong with the navigation today

1. **One gear menu holds three different worlds.** Organization administration, System administration and the
   developer tools share one dropdown, each a flat list of up to ten links. Modern products (GitHub, Linear, Vercel,
   Slack, Notion, Jira) give administration its own **settings area**: a full page with its own grouped left menu.
2. **The Session page does four jobs.** It is the signed-out home page, the sign-in page, the place to create
   organizations, and a debug page (token times, user id, scope). People expect a sign-in page, a short first-run
   flow ("create your organization"), and their account details under their avatar.
3. **Switching organization is hidden** in the profile menu. Modern apps put the current organization at the top of
   the sidebar, with a switcher (Slack, Linear, Notion, Vercel).
4. **A project's pages are in two places.** Its issues are in the sidebar; its settings are in the gear. In modern
   apps the open project shows its own pages together (in the sidebar, or as tabs on the project's header).
5. **Developer tools sit in the product's top bar** (Requests, and Setup, Diagnostics and Mailbox in the gear).
   They belong in a developer panel that only exists while developing.
6. **No search or quick jump.** A command palette (Ctrl K) is now expected: go to a project, an issue or a page.

## The proposed navigation (all options)

**Sidebar, always there:**
- **Organization switcher** at the top: the organization's name, its kind (standard or enterprise); the menu lists
  your other organizations, Create an organization, and Organization settings.
- **Search or jump to… (Ctrl K)**: projects, issues by key, and every page you may open.
- **Your work:** For you (with a count of what is assigned to you), Recent, Starred.
- **Projects:** the ones you opened last, + to create one, All projects. The open project shows its pages: Issues,
  Areas, Project settings (options A, B, C), or the project header shows them as tabs (option D).
- **At the bottom:** Organization settings, and your avatar (Profile and sessions, Switch organization, Sign out).

**Top bar:** where you are (Acme › Projects › Website › Issues), the page's main action (New issue), your avatar.

**Organization settings** (its own area, with Back to Acme), grouped:

| Group | Pages |
|---|---|
| Organization | General (name, address), Sign-in (enterprise only), Projects |
| People | Members, Invitations, Join links (standard only), Access (child organizations only) |
| Access control | Roles, Policies |
| Configuration | Settings |
| Activity | Audit log, Events |
| Your account | Profile and sessions |

**Project settings** (the same layout, for one project): Details, Areas, Members, Access, Roles, Policies, Settings.

**System administration**, for System Admins only: a separate area, reached from the avatar menu, marked so it is
never mistaken for an organization's settings: Organizations, Members, Roles, Policies, Settings, Setting
definitions, Sign-in keys, Audit log, Events.

**Signed out:** a sign-in page (Sign in, Create an account). After a first sign-in with no organization: a short
"Create your organization" step (standard, or enterprise when allowed). The invitation and join pages stay, in the
new look.

**Developer tools** (dev server only): a small floating button that opens a panel with Requests, Setup, Diagnostics,
Mailbox and the session's details now shown on the Session page.

Every page keeps its address, so links and bookmarks keep working: `/acme/projects/WEB/issues`,
`/acme/admin/members` (shown as Organization settings › Members).

## The design options

| | Look | Feels like | Density |
|---|---|---|---|
| **A: Clean** | Light, grey sidebar, indigo accent, thin borders | Linear, Height | Compact (13px text, 38px rows) |
| **B: Midnight** | Dark first (a light theme too), violet accent | Vercel, Linear dark | Compact |
| **C: Friendly** | Warm off-white, rounder, larger text, teal accent | Notion, Asana | Roomy (14px, 46px rows) |
| **D: Enterprise** | Navy sidebar, blue accent, tabs on the project header | Atlassian, Microsoft Fluent | Medium (13.5px, 42px rows) |

Every option gets both a light and a dark theme; the mockups show each one's main theme.

## After a choice

To decide in the design discussion, before any spec:
- **How to build it:** keep MUI and give it a new theme and our own layout components (least change, the e2e tests
  keep their roles and labels), or move to a different component library. My recommendation: keep MUI.
- **The rule going forward:** the chosen design written down (colors, type, spacing, components, the navigation
  rules above) as a steering file, so every UI follows it.
- **The steps:** the shell and navigation first, then the settings area, then page by page, each a small PR with the
  e2e tests green.
