# Tasks: quick search (GU-169)

Requirements (Q1 to Q11) and design approved (2026-12-24). One numbered task at a time, then stop for Rob's review.
Branches: `ui/gu-169-quick-search` (PR 1, the backend), then `ui/gu-169-search-panel` from it (PR 2), then
`ui/gu-169-search-issues` from that (PR 3).

**Gap analysis:** design section 12 (G1 to G12), applied below. Also:
- No package is added; if one is, restart the dev server before e2e (a stale optimized dependency gives a blank page).
- The demo scripts (`demo/`) are not kept working now; GU-171 updates them.
- Until PR 3, the panel's Issues group is not shown (PR 2 has Recent, Projects and Pages), so no control does nothing.
- If a .NET change is built while the API runs, stop the API first (locked files) or ignore only that copy error.

## PR 1: issues across projects without an assignee (backend)

- [x] 1. The repository and the service
  - [x] 1.1 `IIssueRepository` / `IssueRepository`: `ProjectsMatchingAsync(searchTerm)` (design section 2); the reading of
        the text (key, number, title) moves into one private helper used by it and by `ListAcrossAsync`, with no change
        of behavior
  - [x] 1.2 `IssueService.ListAcrossAsync`: no assignee and a non-blank text uses the matching projects; no assignee and
        no text (or whitespace) is still 400 `AssigneeRequired`; an assignee works as before. Update the doc comments
        on the service and on `IssuesController.ListAcross`
  - [x] 1.3 Unit tests in `IssueServiceTests.cs` (G8): the new branch, whitespace, the assignee path unchanged, projects
        the caller may not read left out of rows and total
  - [x] 1.4 Integration tests in `IssueAcrossApiTests.cs`: two tenants (no leak), a project the person may not read,
        `WEB-12`, `web-12`, `12`, title text, paging and total, newest update first
  - [x] 1.5 `dotnet build groundup.sln`; `dotnet test` for `GroundUp.Tests.Unit`, `GroundUp.Tests.Integration` and the two
        Project Tracker test projects; web `tsc`, `eslint`, Vitest unchanged (no web change); the full e2e (For you
        still works)

## PR 2: the search panel, the keys, Recent, Projects and Pages

- [x] 2. The pure parts
  - [x] 2.1 `searchShortcuts.ts` (`isSearchShortcut`, `isSlashShortcut`, `anotherDialogOpen`) and its Vitest (design
        section 6, G11)
  - [x] 2.2 `searchPages.ts` (`searchPages`, `filterPages`, `commonPages`) and its Vitest: an administrator, a member
        with a few permissions, enterprise and standard organizations, a project open or not, System Admin or not
  - [x] 2.3 `searchModel.ts` (`buildGroups`, `flatRows`, `moveHighlight`, `matchParts`, `fallbackHref`) and its Vitest
        (order, limits, View all, wrap, Home and End, the fallback in and out of a project, G6)
  - [x] 2.4 `searchQueries.ts` for projects (`projectSearchQueryOptions`, constants, the key-shaped debounce of 0, G4)
        and its Vitest (the organization is in every key); `useDebouncedValue`
  - [x] 2.5 `tsc`, `eslint`, Vitest green (no UI change yet)

- [x] 3. The control, the panel and the keys
  - [x] 3.1 `useQuickSearch(enabled)`: the window listener (capture phase), open and close, focus back
  - [x] 3.2 `SearchBox` in `TopBar` (box wide, icon below 1100px), shown only in an organization (Q7)
  - [x] 3.3 `SearchPanel` and `SearchRow` (design section 7): combobox and listbox roles, groups, highlight, the live
        region, loading, per-group error, empty state, phone full screen with **Close search**; Recent and Pages before
        typing, Projects and Pages after (G7); Enter and the fallback with the **Search results** page not there yet:
        inside a project it opens the project's issues with `q`, elsewhere View all rows and the fallback are not shown
        until PR 3
  - [x] 3.4 The Projects page reads `q` from the address (`routes/$org/projects.index.tsx`, `ProjectsPage`), and View all
        projects uses it (G2)
  - [x] 3.5 Component behavior (roles and names, arrows, Enter, Escape, an error in one group, empty result): Vitest runs in
        `node` with no Testing Library or jsdom (G13), so it is covered by the e2e spec in task 4 and by the pure model tests; no
        package is added
  - [x] 3.6 All suites green, including the full e2e (G5); screenshots in both schemes: wide with the panel open (before
        typing and with results), collapsed to the icon, and a phone (G12)

- [x] 4. e2e and docs for PR 2
  - [x] 4.1 `e2e/support/app.ts`: `openSearch(page)` and a helper to type and wait for the results
  - [x] 4.2 `e2e/quick-search.spec.ts` (PR 2 part): open by click, `/` and Ctrl K; `/` typed in a field is typed; Ctrl K
        from a field; a project by name and by key; a page (and not one the person may not open); recent projects
        before typing; arrows, Enter and Escape; the focus goes back; no search on System pages; the phone width
  - [x] 4.3 `TESTING.md` and `e2e/README.md` (G9); `BUILD_PHASES.md` note
  - [x] 4.4 All suites green

## PR 3: the issues group, Enter's fallback and the Search results page

- [x] 5. The issues call and the group
  - [x] 5.1 `api/issues.ts`: `searchIssues(state, signal)` (G3); `issueSearchQueryOptions` under `issuesKey`, with the
        organization in the key; Vitest
  - [x] 5.2 The Issues group in the panel (key, title, project; View all after 5; the debounce of 0 for a key-shaped
        text); the model's issue rows and View all; Vitest
  - [x] 5.3 Enter with no pick and the View all row open the fallback (Requirement 5.3), the Issues View all too; Vitest (in a project only for now: the Search results page they go to elsewhere is task 6's, so task 6.1 wires that part)
  - [x] 5.4 All suites green; screenshots with an issue group in both schemes

- [ ] 6. The Search results page
  - [ ] 6.1 `routes/$org/search.tsx` and `SearchResultsPage` (design section 8): issues columns plus project, paging,
        sorting, empty, error and loading states; the route tree is regenerated
  - [ ] 6.2 Vitest for the page (no `q`, results, error); the route test (`routes.test.ts`) still passes
  - [ ] 6.3 All suites green; screenshots of the page in both schemes

- [ ] 7. e2e, docs and the end of the story
  - [ ] 7.1 `e2e/quick-search.spec.ts` (PR 3 part): an issue by key (any case) and by title; `12` alone; a member does not
        see an issue of a project they may not read; Enter with no pick inside a project (its issues with `q`) and
        outside (the Search results page); View all; a search with a project open (project scope) and in another
        organization's tab; a create refreshes an open panel
  - [ ] 7.2 `TESTING.md` and `e2e/README.md` for the issues part; `BUILD_PHASES.md` line for GU-169
  - [ ] 7.3 Full checks; screenshots; Jira: GU-169 comment with the three PRs
