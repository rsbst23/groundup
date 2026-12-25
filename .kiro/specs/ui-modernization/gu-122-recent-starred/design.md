# Design: Recent and Starred (GU-122)

Requirements: `requirements.md` (decisions Q1 to Q12). Rules: `.kiro/steering/ui-design.md`. **Everything is in Project
Tracker** (`apps/ProjectTracker/`): the API (`ProjectTracker.Api`), its tests (`ProjectTracker.Tests.Unit`,
`ProjectTracker.Tests.Integration`) and the web app (`ProjectTracker.Web`). No GroundUp framework project (`src/`) changes:
a star is the sample's own feature, built on GroundUp's existing base classes (`BaseEntity`, `ITenantEntity`,
`BaseTenantRepository`, `BaseController`, `OperationResult`).

## 1. The parts and the three PRs

| Part | PR | Files |
|---|---|---|
| The star entity, table and migration | 1 | `Entities/ProjectStar.cs`, `Data/ProjectTrackerDbContext.cs`, `Data/Migrations/{stamp}_AddProjectStars.cs` (+ designer, snapshot) |
| Repository, service, controller, DTO | 1 | `Repositories/IProjectStarRepository.cs`, `Repositories/ProjectStarRepository.cs`, `Services/ProjectStarService.cs`, `Controllers/StarsController.cs`, `Dtos/StarredProjectDto.cs`, `Services/ProjectTrackerErrorCodes.cs`, `Program.cs` |
| .NET tests | 1 | `ProjectTracker.Tests.Unit/Services/ProjectStarServiceTests.cs`, `ProjectTracker.Tests.Integration/Http/StarApiTests.cs` |
| The web calls and queries, the star button | 2 | `api/stars.ts`, `features/stars/starsQuery.ts`, `features/stars/StarButton.tsx`, tests |
| The star color | 2 | `theme/tokens.ts`, `theme/theme.test.ts` |
| Buttons in the header, the sidebar's •••, the Projects page | 2 | `shell/ProjectHeader.tsx`, `shell/SidebarProjects.tsx`, `shell/ProjectsPage.tsx` |
| The sidebar's order | 2 | `features/stars/sidebarProjects.ts` (pure), `shell/SidebarProjects.tsx` |
| The Starred page | 2 | `features/stars/StarredPage.tsx`, `routes/$org/starred.tsx` |
| Recent: projects with times, issues, clear | 3 | `shell/recentProjects.ts` → `features/recent/recentStore.ts` (one store for both), `features/recent/recentIssues.ts`, `features/recent/timeAgo.ts`, tests |
| Recording an issue | 3 | `issues/IssuePage.tsx`, `issues/IssuesPage.tsx` (the side panel) |
| The Recent page | 3 | `features/recent/RecentPage.tsx`, `routes/$org/recent.tsx` |
| Quick search's Recent group | 3 | `search/searchModel.ts`, `search/SearchPanel.tsx`, `search/searchModel.test.ts` |
| e2e and docs | 2 and 3 | `e2e/recent-starred.spec.ts`, `e2e/support/app.ts`, `TESTING.md`, `e2e/README.md`, `BUILD_PHASES.md` |

## 2. The backend (PR 1)

**Entity** (`Entities/ProjectStar.cs`), as `Area` is built:

```csharp
public sealed class ProjectStar : BaseEntity, ITenantEntity
{
    public Guid UserId { get; set; }          // the person (GroundUp user id)
    public Guid ProjectId { get; set; }
    public DateTime StarredAt { get; set; }   // UTC
    public Guid TenantId { get; set; }        // ITenantEntity
}
```

**Table** (`ProjectTrackerDbContext`): `ProjectTrackerProjectStars`; unique index `(TenantId, UserId, ProjectId)`; index
`(TenantId, UserId, StarredAt)` for the list; foreign key to `Project` with `OnDelete(Cascade)` (Requirement 1.7, as
issues and areas). One migration, `AddProjectStars`, made with `dotnet ef migrations add` against Project Tracker's
context only.

**DTO** (`Dtos/StarredProjectDto.cs`): `ProjectId`, `Key`, `Name`, `StarredAt`. The key and name are the project's now
(joined in the query), never copied into the star.

**Repository** (`ProjectStarRepository : BaseTenantRepository<ProjectStar, StarredProjectDto>`), every query filtered by
the tenant (the base class's `HasTenant` / `TenantContext.TenantId`, as `AreaRepository`):
- `ListAsync(userId)`: the person's stars joined with their projects, oldest `StarredAt` first (then project name, so
  two stars in the same instant keep an order).
- `ExistsAsync(userId, projectId)`, `CountAsync(userId)`.
- `AddAsync(userId, projectId, starredAt)`: a duplicate (the unique index, two clicks at once) is read as "already
  starred", not an error.
- `RemoveAsync(userId, projectId)`: no row is not an error.

**Service** (`ProjectStarService`), the only place that decides:
- The person is `ICurrentUser.UserId`; with none, 401 as the other services.
- `ListAsync`: the repository's list, then `ProjectAccess.CanAsync(ProjectsRead, projectId)` for each (at most 100,
  Requirement 1.5), keeping the readable ones (Requirement 1.2). The stars of unreadable projects stay stored.
- `StarAsync(projectId)`: the project must exist in the organization and be readable (`ProjectsRead`), else 404 as
  `ProjectService.GetByIdAsync`; already starred → 200 with the row; at 100 → 400 `STAR_LIMIT_REACHED` with the field
  error on `projectId`; else add, 200.
- `UnstarAsync(projectId)`: removes the person's star, 200 (as the app's other deletes) whether it was there or not. No read check: a person may
  always remove their own mark.
- No events and no audit entries: a star is a personal preference, not organization data (Jira does not audit stars
  either).

**Controller** (`StarsController : BaseController`, `[Route("api/stars")]`), thin:
- `GET projects` → `ListAsync`
- `PUT projects/{projectId:guid}` → `StarAsync`
- `DELETE projects/{projectId:guid}` → `UnstarAsync`

The request scope header works as everywhere: the tenant comes from the tab's organization or project scope.

**Tests**
- Unit (`ProjectStarServiceTests`, substitutes as `IssueServiceTests`): star, star again, the limit at 100 (and 99
  passes), an unreadable project 404s and adds nothing, a missing project 404s, unstar and unstar again, the list leaves
  out unreadable ones and checks each once, no user is 401.
- Integration (`StarApiTests`, as `IssueAcrossApiTests`): two people's stars stay apart; two organizations stay apart
  (a star in one is not listed in the other, and starring another organization's project is 404); a member who loses
  access no longer sees the star, and sees it again when access returns; deleting the project removes the star (the
  row is gone); the order is oldest first and the list carries the current key and name after a rename and key change;
  the HTTP codes (200, 400 with `STAR_LIMIT_REACHED`, 404).

## 3. The web calls and queries (PR 2)

`api/stars.ts`: `listStarredProjects(signal)`, `starProject(id)`, `unstarProject(id)`, with `StarredProjectDto`
(`projectId`, `key`, `name`, `starredAt`).

`features/stars/starsQuery.ts`:

```ts
export const starsKey = ['stars'] as const;
export function starredProjectsQueryOptions(organizationId: string)   // key: [...starsKey, organizationId]
export function useToggleStar(organizationId: string)                   // mutation: { projectId, starred, project }
export function useIsStarred(organizationId: string, projectId: string): boolean
```

- **Optimistic** (Requirement 2.4): `onMutate` cancels the query, keeps the old list, and writes the new one (adding at
  the end, as the oldest-first order would); `onError` puts the old list back and shows the error message in a
  `Snackbar` (the API's message: the limit, or "This project is no longer available."); `onSettled` invalidates
  `starsKey` for the organization.
- A project's delete (`DeleteProjectDialog`) also invalidates `starsKey`.
- The organization's id is in every key, so tabs and switches never mix stars (as quick search, Q9 of GU-169).

## 4. The star button (PR 2)

`features/stars/StarButton.tsx`: an `IconButton` with a Lucide `Star` (filled when starred), `aria-pressed`, a tooltip
with its name, and the name from its props: in the header **Star project** / **Remove star**; on a Projects page row
**Star {name}** / **Remove star from {name}** (so each row's button is unique). Size `iconSize.toolbar` in the header,
`iconSize.inline` in rows.

The filled star's color: a new token `star` in `tokens.ts` for both schemes (an amber, as Jira's: light about `#b7791f`,
dark about `#f4b857`; the exact values are chosen to pass), added to the palette type and to `theme.test.ts` at 3:1
against `background.paper` and `background.sidebar` in each scheme. The unfilled star uses `text.secondary`.

Places:
- `ProjectHeader`: after the project's name and key, before Project actions (Jira puts the star beside the name).
- `SidebarProjects`: the ••• menu gets **Star project** / **Remove star** as its first item; a starred project's row shows
  a small filled star after its name (`role="img"`, `aria-label="Starred"`), hidden when the sidebar is collapsed.
- `ProjectsPage`: a `StarButton` at the end of each row (`secondaryAction` of the list item), so the row's link stays
  one link.

## 5. The sidebar's order (PR 2)

A pure function (`features/stars/sidebarProjects.ts`), tested in Vitest:

```ts
export function sidebarProjects(starred: readonly ProjectRef[], recent: readonly ProjectRef[], limit = 5): { project: ProjectRef; starred: boolean }[]
```

Starred first (their order), then recent ones not starred (by id), cut to `limit`. `SidebarProjects` calls it with the
stars query (while it loads, the recent ones show alone, so the list never waits on the call) and keeps its 404 rule
for each row. With neither, the first page of projects as today.

## 6. The Starred page (PR 2)

`routes/$org/starred.tsx` renders `StarredPage` (the placeholder goes). `StarredPage`: a `Paper` with the title
**Starred**, the list of starred projects (avatar from `ScopeAvatar`, name, key in `fontFamilyMono`, a link to its Issues,
and a **Remove star** button named **Remove star from {name}**), the empty text with a link to View all projects, and the
`src/components` states. Removing a star takes the row away at once (the optimistic mutation).

## 7. Recent: one store for projects and issues (PR 3)

`shell/recentProjects.ts` becomes `features/recent/recentStore.ts`, generic over the kind, with the same local storage
pattern (`useSyncExternalStore`, the `storage` event, failures ignored):

```ts
interface RecentEntry { id: string; viewedAt: number }                 // ms since 1970
interface RecentProject extends RecentEntry { key: string; name: string }
interface RecentIssue extends RecentEntry { key: string; title: string; projectName: string }
export const MAX_RECENT = 20;                                            // per kind (Requirement 5.2)
export const SIDEBAR_RECENT = 5;
```

- Keys: `project-tracker.recent-projects.{user}.{organization}` (unchanged, so people keep their list) and
  `project-tracker.recent-issues.{user}.{organization}`.
- An old entry with no `viewedAt` is kept, with `viewedAt` 0 ("Viewed earlier" on the page).
- `remember`, `forget`, `clearRecent(userId, organizationId)` (both kinds), `useRecentProjects`, `useRecentIssues`.
- Recording an issue: `IssuePage` when its issue loads, and `IssuesPage` when the side panel shows an issue
  (`selectedIssue`), with the issue's id, key, title and project name. Recording the same issue again moves it to the
  front and updates its key and title.
- Forgetting: where an issue row would show (the Recent page, quick search), a 404 from `GET api/issues/{key}` forgets
  it, as `SidebarProjects` does for projects. The Recent page asks for each shown issue (up to 20, cached with the
  issues' query keys); quick search does not ask (its rows are links, and the issue page shows the 404 if one is gone).
- The existing imports of `recentProjects.ts` move to the new module (sidebar, header, delete dialog, quick search).

`features/recent/timeAgo.ts`: `timeAgo(viewedAt, now)` with `Intl.RelativeTimeFormat` (`numeric: 'auto'`): "just now"
under a minute, then minutes, hours, days, weeks, months; 0 is "Viewed earlier". Tested with fixed times.

## 8. The Recent page (PR 3)

`routes/$org/recent.tsx` renders `RecentPage`: a `Paper` titled **Recent** with **Clear recent** (an `outlined` button,
opening a `Dialog` named **Clear recent** with Cancel and Clear) and two regions, **Projects** and **Issues**, each a
list of up to 20 rows with "Viewed {time ago}" on the right. Empty: the text of Requirement 6.4 (one text for the
page when both are empty; a section with none is left out).

## 9. Quick search's Recent group (PR 3)

`BuildInput.recent` becomes a list of `{ kind: 'project' | 'issue', viewedAt, ... }`; `buildGroups` merges both kinds
newest first and keeps 5 (issues as issue rows). `SearchPanel` passes both stores. Tests in `searchModel.test.ts`.

## 10. The e2e (PR 2 and PR 3)

`e2e/recent-starred.spec.ts`, in the style of `settings-areas.spec.ts`, helpers in `e2e/support/app.ts`
(`starProject(page, name)`, `starredInSidebar(page)`):
- PR 2: star from the header, from the sidebar's •••, from the Projects page; remove; the sidebar shows the starred one
  first; the Starred page lists oldest first and removes; a member who loses access (the project made Private) no
  longer sees the star; a deleted project's star is gone; light and dark.
- PR 3: opening two issues fills Recent newest first with "Viewed"; quick search shows them before typing; Clear recent
  empties the page, the sidebar's recent part and quick search's Recent group.

## 11. Risks

| Risk | What we do |
|---|---|
| The list checks read access once per star (up to 100 checks) | The cap of 100 bounds it; the integration test counts; the web caches it per organization. |
| Two clicks race (star twice) | The unique index; a duplicate counts as starred. |
| Optimistic change, then a refusal | The old list comes back and a message says why. |
| A recent issue's key changes (the project's key changed) | Entries are by id; the next view updates the key; a stale key's link still opens (old keys resolve). |
| Local storage full or blocked | As today: the list is kept for the page only, no error. |
| The new store module breaks existing recent projects | The storage key and shape stay readable; Vitest parses the old shape. |
| A new color | Its contrast pairs are in `theme.test.ts`, both schemes. |

## 12. Gap analysis (before the tasks)

| # | Gap | Resolution |
|---|---|---|
| G1 | `BaseTenantRepository` needs an entity-to-DTO mapper, but the DTO carries the project's current key and name, which the star row does not hold. | A small `ProjectStarMapper` for the base class (id, project id, starred at); `ListAsync` uses its own projection joined with `Projects`. |
| G2 | Projects are deleted for good (no soft delete on `Project`), so the cascade of section 2 holds; migrations run at startup (`MigrationStartupHostedService`). | No extra cleanup code. The integration test reads the table after a delete. |
| G3 | The app has no `Snackbar` yet; the optimistic undo needs a message. | MUI `Snackbar` with an `Alert`, inside `StarButton` (one place); its text from the API's error message, with a fallback. No new component library. |
| G4 | The Projects page's rows are bare `ListItemButton`s, so a second control on a row has no place. | Each row becomes a `ListItem` with `secondaryAction` (the star) around the `ListItemButton`; the link and its name are unchanged. |
| G5 | The palette's type is augmented in `theme/theme.ts` (`declare module '@mui/material/styles'`), as `system` is. | `star: { main: string }` is added there, in `SchemePalette` and both palettes, with its pairs in `theme.test.ts`. |
| G6 | `recentProjects.ts` has its tests (`recentProjects.test.ts`) and five importers. | They move with the module in PR 3 (the tests extended for times and issues); no behavior change for projects before PR 3 except the cap (5 → 20 kept, 5 shown). |
| G7 | `TESTING.md` says Recent and Starred are placeholders (lines 87 and 137). | Updated in PR 2 (Starred, stars) and PR 3 (Recent). |
| G8 | The sidebar's ••• menu gets a new first item; e2e that pick its items by name still work, any that count them would not. | The full e2e run in PR 2 proves it; none counts them today. |
| G9 | `IssuePage` and the side panel already load the issue (`issueQueryOptions`), with its id, key, title and project name. | Recording reads that data; no extra call. |
| G10 | `BUILD_PHASES.md` lists GU-122 with an empty status. | Updated when the story is done. |
| G11 | The sidebar's ••• had no entry for a person who may not change the project, so it was hidden (and `shell.spec.ts` checked that); every row now has Star project. | The ••• shows for everyone, as Jira's; `shell.spec.ts` checks a viewer's menu has Star project and no Project settings. |
| G12 | The small star in a sidebar row is an image named Starred inside the row's link, so the link's name reads "{project} Starred". | Kept (a screen reader hears that it is starred); e2e that pick the sidebar's own **Starred** link use an exact name. |
| G13 | A star shows at once, before the server has it; a test that reloads or leaves the page right after a click can lose the change. | The e2e wait for the `PUT` or `DELETE` to answer (`starChange`) before reloading. The e2e helpers stay in the spec file (two small ones), not in `support/app.ts`. |
