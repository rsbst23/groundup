# Requirements: quick search (GU-169)

The fourth story of the UI modernization (GU-163, `../README.md`; the rules in `.kiro/steering/ui-design.md`). It adds
the top bar's search, as Jira's: one box (and `/` or Ctrl K) to find issues, projects and the pages a person may open.
Recent and Starred (GU-122), the sign-in pages (GU-167) and the pages' content (GU-168) come after. Full-text search
stays GU-135.

**Today** (after GU-165 and GU-166):
- **The top bar** (`src/features/shell/TopBar.tsx`) has no search: GU-165 left it out ("no control that does nothing").
- **Issues of one project:** `GET api/projects/{id}/issues` takes `searchTerm`. A key-shaped text (`WEB-12`) finds that
  issue by its number; other text searches the title. It answers 404 when the person may not read the project's issues.
- **Issues across projects:** `GET api/issues` **needs an assignee** (`multiValueFilters[assigneeId]`) and answers 400
  without one. It was built for For you (the person's own issues). `WEB-12`, `12` and title text work, but only inside
  the named people's issues. Projects the person may not read are left out of the rows and the total.
- **One issue:** `GET api/issues/{key}` (any case, old project keys too); 404 when the person may not read it.
- **Projects:** `GET api/projects` lists the projects the person may open, searched by name or key, ordered by name.
- **Pages:** `settingsAreas.ts` gives each area's pages, already filtered by the person's permissions.
- **Recent:** `recentProjects.ts` keeps the last 5 projects per person and organization (in this browser). Nothing keeps
  recent issues. The Recent and Starred pages are placeholders until GU-122.
- **Keys:** `useSidebarState.ts` handles Ctrl [ on the window, outside fields (`isTypingTarget`).
- **Scope:** each tab sends its own scope as `X-GroundUp-Scope` (`requestScope.ts`).
- **Issues lists** exist only inside a project (`/{org}/projects/{KEY}/issues`); there is no list across projects.

## Decisions (backlog review with Rob, 2026-12-24)

| # | Decision |
|---|---|
| Q1 | **A small backend change:** `GET api/issues` no longer needs an assignee when a search text is given. The per-project read check stays. |
| Q2 | **Enter with no pick:** inside a project, that project's issues filtered by the text. Outside a project, a small **Search results** page (`/{org}/search?q=`) that reuses the issues list table. |
| Q3 | **Results per group:** 5 issues, 5 projects, up to 5 pages, each group with a **View all** row. |
| Q4 | **Debounce** 250 ms; the older request is cancelled; a short cache. A key-shaped text (`WEB-12`) searches at once. |
| Q5 | **Before typing:** the last 5 recent projects and a few common pages (For you, Projects). Recent issues come with GU-122, through the same list. |
| Q6 | **Phone:** a search icon button opens a full-screen search. Below about 1100px the center box is an icon. |
| Q7 | **Only in an organization.** Hidden on System pages and when signed out. |
| Q8 | **Keys:** `/` opens search only outside fields, with no Ctrl, Alt or Cmd held, not while another dialog is open and not while text is being composed (IME). Ctrl K (Cmd K on a Mac) opens it from anywhere and blocks the browser's own Ctrl K. |
| Q9 | **Scope:** queries are keyed by the organization, so a switch or another tab never shows another organization's results. Each tab's scope header is sent as for every call. A project-scoped tab is tested. |
| Q10 | **Three PRs:** (1) the backend change with tests; (2) the search dialog, `/` and Ctrl K, the pages and projects groups, recent items; (3) the issues group, Enter's fallback and the Search results page, and the e2e tests. |
| Q11 | The "No current organization" bug on System Roles and Policies is GU-172, not part of this story. |

## Requirements

### Requirement 1: Opening and closing search

1. The top bar has a **Search** control in the center, before + Create, as Jira's. It is a box with a search icon and
   the hint `Search` (and the shortcut `/` as its tooltip). It is named **Search**.
2. Clicking it, pressing `/` or pressing Ctrl K (Cmd K on a Mac) opens the search panel with the cursor in its input.
3. `/` opens it only when the focus is not in a field (input, text area, select, editable content), no Ctrl, Alt or
   Cmd is held, no other dialog is open, and no text is being composed (IME). `/` typed in a field is typed.
4. Ctrl K opens it from anywhere, also from a field, and the browser's own Ctrl K does not run.
5. Escape closes it; so does a click outside. The focus goes back to where it was.
6. Pressing Ctrl K or `/` while it is open does not open a second one.
7. Search is shown only inside an organization (Q7). On System pages and signed out there is no control and the keys do
   nothing.

### Requirement 2: Before typing

1. With an empty input, the panel shows **Recent** (the person's last recent projects in this organization, Q5) and
   **Pages** (For you, Projects).
2. With no recent project, only the pages show.
3. Recent entries and pages are the same kind of row as results (Requirement 3).

### Requirement 3: Results

1. After typing, results come in labelled groups, in this order: **Issues**, **Projects**, **Pages**. A group with no
   result is not shown.
2. **Issues:** found by key (`WEB-12`, any case, by the project's current key (an old key finds nothing in search; the issue's page still opens by it); `12` alone means issue 12 of any project) or by
   title. A row shows the issue's key, its title and its project's name. Newest update first. Up to 5, then a
   **View all** row (Requirement 5).
3. **Projects:** found by name or key. A row shows the project's name and key. Up to 5, then **View all projects**.
4. **Pages:** the pages the person may open, found by their label or their area's name (for example `members`, `audit`,
   `organization settings`): For you, Projects, the organization's settings pages, Personal settings' Profile, and the
   settings pages of the open project. System administration's pages show for System Admins only. Recent and Starred
   are not listed until GU-122. A row shows the label and its area (for example Members, Organization settings).
5. Only what the person can see: issues and projects come through the APIs (tenant and object-level security apply);
   pages come through the shell's permission checks (`settingsAreas.ts`). A page the person may not open is not shown.
6. The matching text is shown in each row, and every row has an icon (Lucide) for its kind; the kind is also in words
   (the group's heading), never color alone.
7. While results load, the old results stay and the panel shows a loading state; when a request fails, a short error
   with what to do (try again) shows in place of that group, and the other groups still show.
8. Nothing found: "No results for {text}", with the View all row still available.

### Requirement 4: Keyboard

1. The input is a combobox; the results are a listbox with options. Down and Up Arrow move through every row of every
   group, wrapping from the last to the first; Home and End go to the first and last row.
2. Enter opens the highlighted row (Requirement 5). The first row is highlighted when results appear.
3. Escape closes. Tab leaves the input to the panel's close button, not through the page behind.
4. The highlighted row is announced to a screen reader (`aria-activedescendant`), and a change of the results is
   announced politely ("{n} results").
5. A mouse click on a row does what Enter does; moving the mouse does not steal the highlight while the keyboard is used.

### Requirement 5: What a pick opens

1. An issue opens its page (`/{org}/browse/{KEY}`); a project opens its Issues (`/{org}/projects/{KEY}/issues`); a page
   opens its address. Each row is a link, so a middle click or Ctrl click opens it in a new tab.
2. Opening a row closes the panel.
3. **Enter with no row picked** (an empty result, or the View all row): inside a project (its pages and settings), the
   project's issues filtered by the text (`?q=`); elsewhere, the **Search results** page `/{org}/search?q={text}`
   (Requirement 7). An empty text does nothing.
4. **View all** on the Issues group does the same as Enter with no pick; **View all projects** opens Projects with the text.

### Requirement 6: The backend (PR 1)

1. `GET api/issues`: when `searchTerm` is given, `assigneeId` is optional. With no assignee it searches every project the
   person may read the issues of; the read check per project is unchanged and unreadable projects' issues are in neither
   the rows nor the total.
2. With no assignee and no search text it still answers 400 `AssigneeRequired`, as today. Everything with an assignee
   works as today (For you does not change).
3. Search by `WEB-12`, `12` and title text behaves as it does today within the projects searched. The result is newest
   update first; a page of the size asked for (the dialog asks for 5).
4. The cost does not follow the organization's size: the projects to check are those that hold a match, not all
   projects.
5. The layers stay: the controller is thin, the service decides access, the repository queries. No new search engine
   (GU-135).
6. Unit tests (the service: with and without assignee, with and without text, projects the person may not read) and
   integration tests (tenant isolation, object-level access, key and title search, paging) cover every rule.

### Requirement 7: Search results page (PR 3)

1. `/{org}/search?q={text}` shows the organization's issues that match the text, in the shared list table
   (`ListTable`) with the issues list's columns (key, title, project, status, assignee, updated), paging and sorting.
2. It is for issues; the text is in the address (`q`), so a link or a reload works; an invalid or empty `q` shows the empty
   state ("Type something to search").
3. It is not in the sidebar or the gear; people get there from search.
4. Every state (loading, error, empty) uses the components in `src/components`.

### Requirement 8: Both devices and both schemes

1. Wide (1100px and more): the box in the top bar's center, and the panel under it (as Jira's), at a width that fits the
   longest result without scrolling sideways. Below 1100px: an icon button named **Search** replaces the box.
2. Phone (below 600px): the panel is full screen, with a **Close search** button; the keyboard shows for the input.
3. Colors, type and sizes come only from `src/theme/`; a new color goes into `tokens.ts` for both schemes with its pair
   in `theme.test.ts`. Light and dark both work, and the highlighted row is clear in both (not color alone: a mark
   and the `aria-selected` state).
4. Text is sentence case, kept ready for localization.

### Requirement 9: Scope and cache

1. Every search query's key includes the organization's id, so another organization's results never show (a switch of
   organization, another tab).
2. The calls send the tab's scope as every call does. Search works in a tab scoped to a project, and it shows the same
   results as in an organization-scoped tab.
3. A short cache (30 seconds); a create, change or delete of an issue or a project refreshes the results (the same
   invalidation as the issues lists).
4. The older request is cancelled when the text changes.

### Requirement 10: Accessibility and tests

1. The control and the panel have names a test can find: the button **Search**, the combobox **Search**, the groups
   **Issues**, **Projects**, **Pages**, **Recent**, the options by their text, **Close search** on a phone.
2. Vitest: the key handling (`/` in and out of fields, with modifiers, with a dialog open, in IME composition; Ctrl K), the
   page search (permissions, the open project, System Admins), the grouping and the limit of 5, the highlight movement
   and wrap, what Enter opens, the query keys by organization.
3. .NET: Requirement 6.6.
4. e2e (in the style of `e2e/settings-areas.spec.ts`, helpers from `e2e/support/app.ts`): open by click, `/` and
   Ctrl K; `/` typed in a field is typed; find an issue by key and by title, a project by name and by key, a page;
   recent projects before typing; arrows, Enter and Escape; Enter with no pick in and out of a project; a member sees no
   result from a project they may not read; no search on System pages; the phone width.
5. All suites pass; screenshots in both schemes, wide, with the panel open, and on a phone, for each web PR.

## Not in this story

- Full-text search, ranking, other entities (comments, people) and saved filters (GU-135).
- Recent and Starred pages, the star buttons and recent issues (GU-122).
- Search on System pages and when signed out (Q7).
- Fixing System Roles and Policies ("No current organization", GU-172).
- Renaming an organization (GU-170) and the demo videos' scripts (GU-171).
