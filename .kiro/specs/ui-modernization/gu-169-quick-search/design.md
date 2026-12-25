# Design: quick search (GU-169)

Requirements: `requirements.md` (decisions Q1 to Q11). Rules: `.kiro/steering/ui-design.md`. The change is in the web
app (`apps/ProjectTracker/ProjectTracker.Web`) except PR 1, which is in the API (`apps/ProjectTracker/ProjectTracker.Api`).

## 1. The parts and the three PRs

| Part | PR | Files |
|---|---|---|
| Issues across projects without an assignee | 1 | `Services/IssueService.cs`, `Repositories/IIssueRepository.cs`, `Repositories/IssueRepository.cs`, tests |
| The web call and the queries | 2 (issues in 3) | `api/issues.ts`, `features/search/searchQueries.ts` (new) |
| The pages to find | 2 | `features/search/searchPages.ts` (new, from `shell/settingsAreas.ts`) |
| Rows, groups, highlight, matching | 2 | `features/search/searchModel.ts` (new) |
| Opening and the keys | 2 | `features/search/searchShortcuts.ts` (new), `features/search/useQuickSearch.ts` (new) |
| The top bar's control | 2 | `features/search/SearchBox.tsx` (new), `shell/TopBar.tsx` |
| The panel | 2 | `features/search/SearchPanel.tsx` (new), `features/search/SearchRow.tsx` (new) |
| The issues group, Enter's fallback | 3 | `searchQueries.ts`, `SearchPanel.tsx`, `searchModel.ts` |
| The Search results page | 3 | `routes/$org/search.tsx` (new), `features/search/SearchResultsPage.tsx` (new), `routeTree.gen.ts` (generated) |
| e2e | 3 | `e2e/quick-search.spec.ts` (new), `e2e/support/app.ts` |

## 2. The backend (PR 1)

**Today.** `IssueService.ListAcrossAsync` reads the people from `assigneeId` (`AssigneesOf`), answers 400
`AssigneeRequired` without them, asks the repository for the projects that hold their issues
(`ProjectsWithIssuesOfAsync`), keeps the ones the caller may read (`_projectAccess.CanAsync(IssuesRead, projectId)`), and
lists their issues (`IssueRepository.ListAcrossAsync`, newest update first; `WEB-12`, `12` and title text already work
there).

**Change.** One new branch in the service, one new repository method:

```csharp
// IIssueRepository
Task<OperationResult<IReadOnlyList<Guid>>> ProjectsMatchingAsync(string searchTerm, CancellationToken ct = default);
```

- `ProjectsMatchingAsync` returns the distinct project ids (of the current tenant, as every query here) that hold an
  issue the text finds. It uses the same reading of the text as `ListAcrossAsync` (a key `WEB-12`: that project key and
  that number; a number `12`: that number; other text: the title contains it, case-insensitive). So the two cannot
  disagree. The reading of the text moves into one private helper both methods use (a small refactor inside the same
  file, no change of behavior).
- `ListAcrossAsync` in the service: when `AssigneesOf(filter)` finds no person **and** `filter.SearchTerm` is not blank,
  the candidates come from `ProjectsMatchingAsync(searchTerm)` instead of `ProjectsWithIssuesOfAsync`. From there it is
  the same code: the read check per project, then `_repository.ListAcrossAsync(allowed, filter, ct)`. No search text and
  no assignee still answers 400 `AssigneeRequired`; Unassigned alone, more than 20 assignees and bad ids still answer 400.
- An assignee together with a text works as today (the assignee's projects, filtered by the text).
- The API's text (the doc comments on `ListAcross`, `ListAcrossAsync`) says so. The controller does not change: it
  stays a thin adapter.
- The web's `listIssuesAcross` (For you) is untouched: it always sends the assignee.

Layering: controller, service (access), repository (query); no `DbContext` outside the repository.

Cost: the check per project follows the number of **projects holding a match**, not the number of issues or all
projects. A very common word can match many projects (see the risks).

Tests (Requirement 6.6):
- Unit (`ProjectTracker` unit tests, `IssueService`): no assignee with text uses the matching projects; no assignee and
  no text is still 400; whitespace text counts as no text; an assignee with text uses the assignee's projects; projects
  the caller may not read are left out of rows and total.
- Integration: two tenants (no leak); two projects, one the person may not read; `WEB-12`, `web-12`, `12` and
  title text; paging and the total; newest update first.

## 3. The web call and the queries (PR 2, issues in PR 3)

`api/issues.ts` gets `searchIssues(state: ListState, signal)`: `GET /api/issues` with `listPath` (search text, paging, sort)
and no assignee. The panel asks with `{ page: 1, pageSize: 5, q: text }`; the Search results page (PR 3) asks with the
list table's own state, so both use one call (gap G3).

`features/search/searchQueries.ts`:

```ts
export const SEARCH_LIMIT = 5;
export const QUICK_SEARCH_DEBOUNCE_MS = 250;   // not SEARCH_DEBOUNCE_MS: the lists' (300) already has that name
export const SEARCH_STALE_MS = 30_000;

export function issueSearchQueryOptions(organizationId: string, text: string)  // key: [...issuesKey, 'search', organizationId, text]
export function projectSearchQueryOptions(organizationId: string, text: string) // key: [...projectsKey, 'search', organizationId, text]
```

- The issue key sits under `issuesKey` and the project key under the projects' key, so the invalidation that a create,
  change or delete already does refreshes them (Requirement 9.3). The organization's id is in every key (Q9).
- `queryFn` passes TanStack's `signal`, so the older request is cancelled (Requirement 9.4). `staleTime` 30 s,
  `placeholderData: keepPreviousData` (the old results stay while the next load, Requirement 3.7), `enabled` only for a
  non-blank text.
- The projects call is `listProjects(1, SEARCH_LIMIT, text, signal)` (name or key, ordered by name).
- `retry: false` for 4xx, as `issueQueryOptions`.

**Debounce.** `useDebouncedValue(text, delay)` (small hook in `features/search/`). The delay is 0 when the text is
key-shaped (`ISSUE_KEY_PATTERN` from `issueSearch.ts`), else 250 ms (Q4). Trimmed text is what is searched.

## 4. The pages to find (`searchPages.ts`, PR 2)

```ts
interface SearchPage { label: string; area: string; href: string; icon: LucideIcon; keywords: string[] }
export function searchPages(input: { organization; project; me; isSystemAdmin }): SearchPage[]
export function filterPages(pages: SearchPage[], text: string): SearchPage[]   // at most SEARCH_LIMIT
export function commonPages(pages: SearchPage[]): SearchPage[]                 // For you, Projects
```

- It builds the list from `organizationArea`, `projectArea` (only when a project is open), `personalArea` and
  `systemArea` (only for System Admins), which already hold only the pages the person may open and their addresses.
  For you and Projects are added for everyone in an organization. Nothing is built for the permissions again: a new page
  in an area is found by search with no other change.
- `area` is the area's title (Organization settings, Project settings, Personal settings, System administration, or
  `Your work` for For you and Projects).
- `filterPages` matches the label or the area's title, case-insensitive, by words (`org mem` finds Organization
  settings, Members), in the area order. Recent and Starred are not in the list until GU-122.
- Needs `useSession` (`me`) and `useShellScopes`; they are read where the panel is, not passed down.

## 5. The model: rows, groups and highlight (`searchModel.ts`, PR 2)

A pure module, tested in Vitest.

```ts
type SearchRow =
  | { kind: 'issue'; id: string; href: string; key: string; title: string; project: string }
  | { kind: 'project'; id: string; href: string; key: string; name: string }
  | { kind: 'page'; id: string; href: string; label: string; area: string }
  | { kind: 'all-issues'; id: 'all-issues'; href: string }       // View all
  | { kind: 'all-projects'; id: 'all-projects'; href: string }    // View all projects
interface SearchGroup { title: 'Recent' | 'Issues' | 'Projects' | 'Pages'; rows: SearchRow[] }

export function buildGroups(input): SearchGroup[]                  // order and limits, empty groups dropped
export function flatRows(groups: SearchGroup[]): SearchRow[]       // what the arrows walk
export function moveHighlight(count: number, current: number, key: 'ArrowDown' | 'ArrowUp' | 'Home' | 'End'): number
export function matchParts(text: string, query: string): { text: string; match: boolean }[]
export function fallbackHref(input): string | null                 // Requirement 5.3
```

- With an empty text: groups `Recent` (recent projects as `project` rows) and `Pages` (`commonPages`).
- With text: `Issues` (up to 5, then the View all row when the API says there are more, i.e. `totalRecords > 5`),
  `Projects` (the same, View all projects), `Pages`.
- `moveHighlight` wraps, and `Home` and `End` go to the ends. The first row is highlighted when the rows change
  (index 0); with no rows the index is -1.
- `matchParts` is for the bold part of a row's text (no HTML string, so no injection: the parts are rendered as React
  nodes).
- `fallbackHref` (Requirement 5.3): with a project open (`useShellScopes().project`, also on its settings pages and an
  issue's page) `{project address}/issues?q={text}`; elsewhere `/{org}/search?q={text}`; empty text: null. Addresses
  come from `scopeHref` as the rest of the shell, with the text in the search params through the router's
  `buildLocation`, never by hand-made strings.

## 6. Opening and the keys (PR 2)

**`searchShortcuts.ts`** (pure, as `isToggleShortcut`):
- `isSearchShortcut(event)`: `event.key.toLowerCase() === 'k'` with Ctrl or Cmd (`metaKey`), no Alt, no Shift.
- `isSlashShortcut(event, activeElement, anotherDialogOpen)`: `event.key === '/'`, no Ctrl, Alt or Meta, not
  `event.isComposing` (and not `keyCode === 229`), `!isTypingTarget(activeElement)`, and no other dialog open.
  `isTypingTarget` is reused from `useSidebarState.ts` (exported already).
- `anotherDialogOpen()`: a `[role="dialog"]` or `[role="presentation"]` in the document that is not the search panel
  (MUI's modals), which also covers the account menu (a popover is a `role="presentation"`).

**`useQuickSearch(enabled)`** returns `{ open, openSearch, closeSearch }`. One `keydown` listener on `window`, in the
capture phase, while `enabled` (an organization is open): for Ctrl K, `preventDefault()` and open; for `/`
(outside fields), `preventDefault()` (so the `/` is not typed into the input that gets the focus) and open. It saves
`document.activeElement` when opening and focuses it again on close (MUI's Dialog does this with `disableRestoreFocus`
left off). Pressing either key while open does nothing more (the panel is the only modal it opens).

`enabled` is `organization !== null`: no listener, no control on System pages and signed out (Q7).

## 7. The control and the panel (PR 2)

**`SearchBox`** (in `TopBar`, between the organization switcher and + Create):
- Wide (1100px and more, `useMediaQuery`, as `useSidebarState`): a button styled as a box (`variant="outlined"`,
  `border.control`, `text.secondary`, a Lucide `Search` icon, the word `Search` and a small `/` badge), wide enough to be a target,
  with the accessible name **Search**. Its tooltip says `Search (/ or Ctrl K)`.
- Below 1100px: an `IconButton` named **Search** (`iconSize.toolbar`).
- Both open the panel. No new color: `border.control`, `text.secondary`, `background.subtle` from the theme.

**`SearchPanel`**: an MUI `Dialog` (`Dialog` is the steering's choice for short tasks), `scroll="paper"`,
`aria-label="Search"`:
- Wide: placed near the top and centered (`sx` on the paper: top margin, width `min(40rem, 100% - margin)`); a click
  outside or Escape closes (the Dialog's own).
- Phone (below 600px): `fullScreen`, with a **Close search** icon button next to the input.
- The input: a `TextField` (small, visible label **Search** through `slotProps`, with a Lucide `Search` start adornment)
  with `role="combobox"`, `aria-expanded`, `aria-controls` (the listbox), `aria-activedescendant` (the highlighted row's
  id), `aria-autocomplete="list"`, `autoComplete="off"`, and `enterKeyHint="search"`.
- The list: `role="listbox"` named by the panel; each group a `role="group"` with its heading as `aria-labelledby`; each
  row a `role="option"` with `aria-selected`, an `id`, and rendered as a link (`href`) so middle click works (the
  option's click does `handlePlainClick` + `router.navigate`, as the shell's links do).
- `SearchRow`: icon (Lucide: `FileText`/the issue-type icon already used by `issueColumns`, `FolderKanban`, the page's
  own icon), the text with `matchParts` in a heavier weight (not a color), a muted second line or right-hand text
  (the project's name, the key, the area). The highlighted row: `primary.soft` background, `primary.onSoft` text and a 2px
  left bar in `primary.main`; it works in both schemes with the colors the theme already pairs (contrast is checked in
  `theme.test.ts` for them).
- The keys on the input: ArrowDown/Up/Home/End move (`moveHighlight`, scroll the row into view); Enter opens the
  highlighted row (`router.navigate`) or the fallback (below); Escape closes (Dialog). The mouse's `onMouseMove` (not
  `onMouseEnter`) sets the highlight, so scrolling does not steal it (Requirement 4.5).
- A polite live region (`aria-live="polite"`, visually hidden) says `{n} results` after a load.
- States: loading (a thin `LinearProgress` under the input while a request runs, old rows kept), error per group (a short
  line with a **Try again** button, `ErrorPanel` is too large here, so it is a small inline form of the same words), and
  empty (`No results for "{text}"`, with the View all row below it).
- Strings are constants at the top of the file (ready for localization, as the other shell files).

**Enter:**
1. While the text just typed has not been searched yet (debounce or a request for it is pending), Enter is ignored;
   the loading state is on screen.
2. With a highlighted row: opens it. (The View all rows are rows: they open `fallbackHref`/Projects with the text.)
3. With no row (empty result): `fallbackHref` (Requirement 5.3); with an empty text nothing happens.

Opening anything closes the panel and clears the text. Reopening starts empty (Requirement 2).

## 8. The Search results page (PR 3)

- Route `routes/$org/search.tsx`: `validateSearch: listSearchSchema` (`q`, `page`, `size`, `sort`, as the lists' `listSearch`
  with `q` required to show results); the component takes the organization from the route context, as `for-you.tsx`.
- `SearchResultsPage`: a page title `Search results`, and `ListTable` with the issues' columns from `issueColumns.tsx`
  plus the project's name; the data from `searchIssues` through `useQuery` with a key under `issuesKey`
  (`[...issuesKey, 'search-page', organizationId, state]`). Row links go to the issue's page, as the other lists.
  No column filters (the story's text search only).
- No `q`: the empty state `Type something to search`. A failing call: `ErrorPanel`; loading: the list's own skeleton.
- It is not in the sidebar, the gear or the pages found by search.
- The list's own search box on this page is the same `q` (typing there changes the address, as on the other lists).

## 9. Scope and cache

- Every query key has the organization's id (Section 3). `apiFetch` already sends the tab's scope; nothing new is
  done by search. The e2e test runs a search with a project open (the tab is scoped to the project) and in another
  tab on another organization.
- Switching organization changes the id, so the old results are not shown; the panel closes on navigation.
- `invalidateQueries({ queryKey: issuesKey })` (which creates, changes and deletes do) refreshes the open panel's issue
  results; projects' invalidation does the same for projects.

## 10. The tests

- Vitest (PR 2): `searchShortcuts.test.ts` (`/` in a field, in a text area, in a select, in editable content, with
  Ctrl/Alt/Meta, in IME composition, with a dialog open; Ctrl K and Cmd K, Shift, Alt), `searchPages.test.ts` (an
  administrator, a member with a few permissions, an enterprise and a standard organization, a project open or not, a
  System Admin and not; word matching; the limit), `searchModel.test.ts` (groups and order, empty groups, the limit,
  View all, `moveHighlight` wraps, `matchParts`, `fallbackHref` in and out of a project and for empty text),
  `searchQueries.test.ts` (keys have the organization; the key-shaped debounce is 0).
- Vitest component tests with Testing Library for `SearchPanel` (roles and names, arrows and Enter, Escape, an error in
  one group, empty result).
- .NET (PR 1): Section 2's tests.
- e2e (PR 3, `e2e/quick-search.spec.ts`, in the style of `settings-areas.spec.ts`, no fixed waits): Requirement 10.4's list.

## 11. Risks

| Risk | What we do |
|---|---|
| A common word matches issues in many projects, so the read check runs for each of them | The check is per project, not per issue; PR 1's integration test measures the number of calls; the dialog asks only for 5 rows. If it proves slow, a later change can cap the projects checked or cache the check per request (a note in Jira, not in this story). |
| `/` typed into a field, a menu or a rich text editor | `isTypingTarget` and the open-dialog check; unit tests for each; e2e types `/` in the issue title field. |
| Ctrl K is the browser's own shortcut | `preventDefault` in the capture phase on `window`; Jira does the same. |
| The first row is highlighted at once, so Enter never reaches the fallback while there are results | By design (Requirement 4.2): the View all row, last in the Issues group, is how a person reaches the full list. The Search results page and the fallback show for no results. |
| A late answer replaces newer text's rows | The query key has the text, the old request is cancelled, and Enter is ignored while the text is not searched. |
| The panel for System pages and signed out | Not rendered (Q7), and the listener not attached. |
| Dialog focus trap with the combobox | The combobox keeps the focus in the input and uses `aria-activedescendant`; options are not focusable. |
| A new color for the highlight | None: it uses the theme's `primary.soft` and `primary.onSoft`. |

## 12. Gap analysis (before the tasks)

| # | Gap | Resolution |
|---|---|---|
| G1 | The story's text says "existing list APIs", but `GET api/issues` needs an assignee, so it cannot search all issues. | PR 1 (Q1). Decided. |
| G2 | **View all projects "opens Projects with the text"**, but the Projects page keeps its search in component state and its route has no address parameter. | PR 2 adds a `q` search param to `routes/$org/projects.index.tsx` (`listSearchSchema`'s `q` only) and `ProjectsPage` starts from it. A link or reload keeps the text. Two small files. |
| G3 | `searchIssues` was drawn with its own parameters. The lists use `listPath(state)`, and `ListTable` has its own search box that writes `q`. | One call, `searchIssues(state)`, used by the panel (`pageSize: 5`) and by the Search results page (the table's state). Section 3 is updated. |
| G4 | `features/list/debounce.ts` already exports `SEARCH_DEBOUNCE_MS` (300 ms) and `useDebouncedCallback`. | Quick search keeps Q4's 250 ms as `QUICK_SEARCH_DEBOUNCE_MS`; no change to the lists. |
| G5 | `e2e/enterprise.spec.ts:495` uses `page.getByLabel('Search')` on System > Organizations. A top-bar control named Search could make that locator match two elements. | There is no search control on System pages (Q7), so it stays unique. The full e2e run in PR 2 proves it; the other specs scope to `main`. |
| G6 | An issue's page (`/{org}/browse/WEB-12`) counts as "inside a project" for Enter's fallback. | `useShellScopes().project` is already set there (see its comment), so the fallback goes to that project's issues. |
| G7 | The Recent group holds projects only. Recent entries are kept per person and organization in this browser (`recentProjects.ts`), so a person on a new browser sees none. | Accepted: the Pages group shows alone then (Requirement 2.2). Recent issues come with GU-122. |
| G8 | Existing tests to extend: `ProjectTracker.Tests.Unit/Services/IssueServiceTests.cs` (`ListAcrossAsync_...`) and `ProjectTracker.Tests.Integration/.../IssueAcrossApiTests.cs`. | PR 1 adds its tests there, in their style. |
| G9 | `TESTING.md` (the manual test guide) and `e2e/README.md` do not mention search. | Updated in PR 3 (the search steps, the `openSearch` helper). |
| G10 | `BUILD_PHASES.md` lists GU-169 with an empty status. | Its line is updated when the story is done. |
| G11 | The Dialog traps focus and closes on Escape; opening it from a field, and `/` must not type into the new input. | `preventDefault` on `/`; a unit test and an e2e step cover it. |
| G12 | The mockups have no search panel. | PR 2 starts with a look in both schemes (screenshots) before more is built on it; Rob reviews them with the PR. |
| G13 | Vitest runs in `node` (no jsdom, no Testing Library), so a component test of `SearchPanel` is not possible without a new package. | No package is added. The panel's rules are in pure modules with Vitest tests (`searchModel`, `searchShortcuts`, `searchPages`); the panel itself is covered by the e2e spec (task 4). |
| G14 | Design section 4 had `searchPages` read the person's permissions; the settings menus read them from a session in the organization's scope, which differs from the tab's. | `searchPages` takes the finished `SettingsArea` objects (what the menus show), so it decides no permission itself and is pure. The panel builds them as `SettingsMenu` does. |
| G15 | The constants and `searchDelay` needed by the model came before `searchQueries.ts` in the order of the tasks. | `searchConstants.ts` holds `SEARCH_LIMIT`, `QUICK_SEARCH_DEBOUNCE_MS` and `SEARCH_STALE_MS`; `searchQueries.ts` has `searchDelay` and the projects query. Addresses with the text are plain strings (`?q=`), as `issueInListHref` does. |
| G16 | `/{org}/search` is a new top-level word of an organization's addresses: on an organization's own host it is `/search`, and it may not be a slug. | `search` is added to `pageWords.json` `hostPages` and to `ProjectTrackerAddresses.PageWords` (the test that checks they agree passes). |
| G17 | The e2e helper `searchAndEnterScope` filled `getByLabel('Search')` before the Projects page showed; with `/$org/search` in the router's dev tools the label matched twice. | The helper waits for the Projects heading and uses an exact label (a hidden race, not a change of behavior). |
