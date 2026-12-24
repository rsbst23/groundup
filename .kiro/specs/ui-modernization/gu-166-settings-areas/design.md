# Design: settings areas (GU-166)

Requirements: `requirements.md` (decisions Q1 to Q9). Rules: `.kiro/steering/ui-design.md`. Everything here is in the
web app (`apps/ProjectTracker/ProjectTracker.Web`) except one comment in `JoinLinkService` (§12).

## 1. The parts and the two PRs

| Part | PR | Files |
|---|---|---|
| The areas' contents (pages, groups, icons, permissions) | 1 (System, Personal in 2) | `shell/settingsAreas.ts` (new, replaces the page lists in `shellLinks.ts`) |
| Which area a page is in | 1 | `shell/useSettingsArea.ts` (new) |
| The area's menu | 1 | `shell/SettingsMenu.tsx` (new), `shell/Sidebar.tsx` (`SidebarLink` gets prefix selection) |
| The layout | 1 | `shell/ShellLayout.tsx` |
| The gear | 1 and 2 | `shell/GearMenu.tsx` |
| Project actions | 1 | `shell/ProjectHeader.tsx` |
| Back to your work | 2 | `shell/lastOrganization.ts` (new) |
| System band color | 2 | `theme/tokens.ts`, `theme/theme.test.ts`, `theme/components.ts` if needed |
| Personal settings, Session tab | 2 | `routes/session.tsx`, `session/components/SessionDetails.tsx` split, `shell/DeveloperPanel.tsx` |
| GU-162 | 1 | `joinLinks/JoinLinksPage.tsx`, `JoinLinkService.cs` (comment) |
| e2e helpers and specs | 1 and 2 | `e2e/support/app.ts`, the specs that open the gear |

## 2. Which area a page is in (`useSettingsArea`)

From the router's matches, as `useShellScopes` reads them (no address parsing):

| Deepest match's route id starts with | Area |
|---|---|
| `/$org/projects/$key/admin/` | `project` |
| `/$org/admin/` | `organization` |
| `/system/admin/` | `system` |
| `/session` | `personal` |
| anything else | none (the work sidebar, or nothing in System as today) |

`useSettingsArea(): SettingsAreaKind | null`. A route test (`routes.test.ts` style) checks that every route file under
`admin` maps to an area, so a new page cannot fall outside one.

## 3. The areas' contents (`settingsAreas.ts`)

```ts
interface AreaPage { label: string; page: string; icon: LucideIcon; anyOf?: readonly string[] }
interface AreaGroup { title: string | null; pages: readonly AreaPage[] }
interface AreaEntry { label: string; href: string; icon: LucideIcon }       // what the menu shows
interface SettingsArea { title: string; subtitle: string | null; back: { label: string; href: string }; groups: { title: string | null; entries: AreaEntry[] }[] }
```

- `organizationArea(organization, chain, me)`, `projectArea(project, chain, me, hasAccessPage)`, `systemArea(me)`,
  `personalArea()` return a `SettingsArea` with **only the pages the person may open** (Q2); an empty group is
  dropped.
- The permissions (`anyOf`) are today's (`shellLinks.ts`): Members by `MembersRead` or `RolesAssign`; Invitations,
  Join links, Sign-in, Roles, Policies, Events, Audit log by their read permission; Projects, Settings and Access open
  for every member. Enterprise and child-organization rules as today (Sign-in for enterprise only, Access for a child
  organization only, Join links for standard only, §12).
- `firstPage(area): string | null`: the first entry's address (Requirement 2.3, 3.4).
- `isOrganizationAdmin(organization, chain, me)`: whether any page **with an `anyOf`** opens (Q9). Projects, Settings
  and Access do not count.
- The gear's and the project menu's items (`ShellItem`, `organizationItems`, `projectItems`, `systemItems`) are
  removed from `shellLinks.ts` once nothing uses them (PR 1 for organization and project, PR 2 for System).
  `organizationLink` and `developerItems` stay.

Icons (Lucide, `iconSize.inline`):

| Page | Icon | Page | Icon |
|---|---|---|---|
| Projects | `FolderKanban` | Details | `Info` |
| Sign-in | `LogIn` | Areas | `LayoutGrid` |
| Members | `Users` | Organizations | `Building2` |
| Invitations | `MailPlus` | Setting definitions | `ListTree` |
| Join links | `Link` | Sign-in keys | `KeyRound` |
| Access | `UserCheck` | Profile | `UserRound` |
| Roles | `BadgeCheck` | Audit log | `History` |
| Policies | `ScrollText` | Events | `Activity` |
| Settings | `SlidersHorizontal` | | |

## 4. The area's menu (`SettingsMenu`)

```
← Back to Acme                       (a link, ArrowLeft icon)
Organization settings                (subtitle2)
Acme                                 (caption, text.secondary)
ORGANIZATION                         (group heading, overline style from the theme)
  ▢ Sign-in
  ▢ Projects
PEOPLE
  ▢ Members   ← selected
  …
```

- A `List component="nav"` with `aria-label` = the area's title. Each group is a `List` with a `ListSubheader`
  (`aria-labelledby` it); a group without a title (Project settings, Personal settings) has none.
- Entries reuse `SidebarLink` with a new prop `selectPrefix`: selected when the current route path equals the entry's
  or **starts with the entry's path and a `/`** (a role's page `/acme/admin/roles/{id}` selects Roles; `admin/settings`
  does not select on `admin/settings-definitions`). Paths go through `canonicalPathname` (GU-165), so the own host
  works. Selected entries have `aria-current="page"` (already in `SidebarLink`).
- **Collapsed:** Back is an icon button with its label as tooltip and name; the title and group headings are hidden;
  a `Divider` separates the groups; entries are icons with tooltips (as the sidebar's).
- **Loading:** until the permissions are known, only Back and the title show (no entries appear and then vanish).
- **Permissions read:** Organization settings uses the organization's session (`sessionQueryOptions(scopeKey(org))`,
  as `GearMenu` does today). Project settings uses the project's session (the tab is in the project there, as
  `ProjectHeader` reads it). System uses `me`.

## 5. The layout (`ShellLayout`)

- `const area = useSettingsArea()`. The left column is the `SettingsMenu` when there is an area, else the `Sidebar`
  in an organization, else nothing.
- The column's mode (wide, narrow, phone), collapsed state, Ctrl [ and phone drawer are `useSidebarState`'s, shared:
  the same remembered choice (`pt-sidebar`), Q7. The top bar's toggle shows whenever there is a column.
- On a project's settings pages the `ProjectHeader` is not rendered (Requirement 3.5); on its other pages it is, as
  today.
- System pages now have a column (System administration's menu); D7 of GU-165 (no *work* sidebar in System) still
  holds.

## 6. The gear (`GearMenu`)

**PR 1:**
- The Organization section is one item, **Organization settings**, going to `firstPage(organizationArea(…))`, shown
  when `isOrganizationAdmin` (Q9). The System section stays as today.

**PR 2:**
- Three entries, links (`ShellMenuItem` with `href`), in Jira's order: **Personal settings** (`/session`),
  **Organization settings** (as PR 1), **System administration** (`/system/admin/organizations`, the area's first page,
  System Admins only). No section headings.
- The button and the menu are named **Settings** (were `Administration`).
- The gear always shows for a signed-in person (Personal settings is always there); signed out it is hidden.

## 7. Project actions (`ProjectHeader`)

The ••• menu has two items: **Project settings** (shown by D11 of GU-165, the same check as the sidebar's
`useCanInProject`; goes to `firstPage(projectArea(…))`, Details) and **Delete project** (as today). The settings pages
are no longer listed there.

## 8. Back

| Area | Label | Goes to |
|---|---|---|
| Organization settings | Back to {organization} | its For you (`scopeHref(org, chain, 'for-you')`) |
| Project settings | Back to {project} | its Issues |
| System administration, Personal settings | Back to your work | the last organization's For you, else `/` |

**The last organization** (`lastOrganization.ts`, PR 2): when the shell shows an organization (`useShellScopes`), its
For you address is kept in `sessionStorage` (`pt-last-organization`; per tab, as the tab's scope is). Read when
leaving System or Personal settings; nothing kept (a new tab opened on `/system/…`) means `/`, which goes to the
session's default scope. A stored address on another host cannot happen (sessionStorage is per origin).

## 9. System administration's band (PR 2)

- New palette keys in `tokens.ts`, both schemes: `system.soft` (the band's background) and `system.onSoft` (its text
  and icon). A warm amber, so it never looks like an organization's indigo. The values are picked in the task and
  checked in `theme.test.ts`: `system.onSoft` on `system.soft` at 4.5:1 or more, in light and dark.
- The band is the top of the menu: a `Box` with the `ShieldCheck` icon and **System administration**, under Back.
  Collapsed: the icon alone on the band color, with the label as tooltip.
- Groups: Organizations (Organizations); People and access (Members, Roles, Policies); Configuration (Settings, Setting
  definitions, Sign-in keys); Activity (Audit log, Events). `/system` still redirects to Members (unchanged address
  rule); the gear's entry opens Organizations.

## 10. Personal settings and the developer panel's Session tab (PR 2)

`SessionDetails` mixes things for people and for developers. It is split:
- **`ProfileDetails`** (Personal settings › Profile, everyone): Name, Email, and **Default scope** with **Make this my
  default**. Make this my default is a feature people use (which organization or project opens first), so it stays
  here rather than moving to the developer panel. **This tab's scope** stays beside it too (task 5): the button acts on
  that scope, so without it nobody can tell what "this" is. It is also in the Session tab.
- **The developer panel's Session tab** (dev server only): User id, Current tenant, This tab's scope, Roles, Token
  issued, Token expires, Signed in at, and Refresh token.
- The rest of `/session` (the sign-in landing, the organizations, Create an organization, the enterprise panel, Sign
  out) stays as today, under Profile, for GU-167.
- `DeveloperPanel`'s `Tabs` get real state: **Requests** and **Session** are panels; Setup, Diagnostics and Mailbox stay
  link tabs.
- `scope-per-tab.spec.ts` reads This tab's scope from the developer panel's Session tab, and Default scope from Profile.

## 11. Setting definitions

The label "Settings definitions" becomes **Setting definitions** in the menu and the page's title (and the
`settings.spec.ts` check). The address `/system/admin/settings-definitions` is unchanged.

## 12. Join links in an enterprise organization (GU-162, PR 1)

- `organizationArea` leaves Join links out when the organization has the `enterprise` tag (`hasTag(…,
  SCOPE_TAG.enterprise)`, as Sign-in is put in today).
- `JoinLinksPage`, in an enterprise organization, shows an information panel instead of the list: "Join links are not
  available in an enterprise organization. People join through an invitation, or by signing in with your company's
  account." It makes no join-link request (the API would answer 422).
- `JoinLinkService.cs` line 147: the summary becomes "The current tenant; join links are refused for enterprise tenants
  by design." No behavior change.

## 13. The e2e helpers

- `openArea(page, label)`:
  - **Project pages** (in a project): Project actions › Project settings, then the menu entry `label` in the
    `navigation` named `Project settings`.
  - **Organization pages:** the gear › Organization settings, then the entry in `Organization settings`.
  - **System pages** (`System members`, `Settings admin`): PR 1 as today; PR 2 the gear › System administration, then
    the entry.
  - **Session:** unchanged (the account menu's Profile and sessions).
- Specs that open the gear directly (`enterprise`, `scoped-access`, `settings`, `shell`, `sign-in-keys`) change to the
  areas' menus. Specs that check a disabled item with its reason change to checking that the entry is absent (Q2);
  the page itself, opened by address, still shows its refusal.
- New e2e (`settings-areas.spec.ts`): a Tenant Admin's Organization settings (the groups in order, Back, a role's page
  selects Roles); a member with only some permissions; Ada in Acme (no Join links, the page's message); Project
  settings from the header and the sidebar (no project header there, Back to the project); the menu collapsed and on a
  phone. PR 2 adds System administration (band, groups, Back to your work) and Personal settings with the Session tab.

## 14. Risks

- **e2e churn:** about 31 places open the gear or read its items. Mitigation: most go through `openArea`; the direct
  ones are listed above and change in the same PR.
- **A page outside every area:** the route test in §2.
- **Flashing menus while permissions load:** §4's loading rule.

## 15. Gap analysis (before the tasks)

| # | Gap | Resolution |
|---|---|---|
| G1 | `TESTING.md` (the manual test guide) mentions the gear 36 times; `e2e/README.md` describes `openArea`. | Updated in the PR that changes them: the organization and project steps in PR 1, System and Personal in PR 2. |
| G2 | A signed-in person with no organization on Personal settings: Back to your work would go to `/`, which comes back to `/session`. | Back is hidden when no last organization is kept and the person has no current organization and is not a System Admin. |
| G3 | On a phone, following an entry or Back must close the drawer, as the sidebar's links do. | `SettingsMenu` takes `onNavigate`, passed to every link, Back included. |
| G4 | The gear's Organization settings entry depends on the organization's permissions, which load after the gear. | The entry shows once they are known (no entry that appears and vanishes, or the reverse). |
| G5 | A page opened by its address that the person may not open. | The menu shows the pages they may open, none selected; the page shows its refusal as today. |
| G6 | Detail pages that must select their entry. | `members/{id}/permissions`, `roles/{id}`, `policies/{id}`, `settings/{key}` at every level; covered by Vitest on the selection rule and one e2e. |
| G7 | User-facing strings. | The areas' titles, groups and labels live in `settingsAreas.ts` (one place), as the app's other strings do today. |
| G8 | `BUILD_PHASES.md` lists GU-166. | Its line is updated when the story is done. |