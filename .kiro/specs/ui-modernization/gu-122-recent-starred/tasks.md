# Tasks: Recent and Starred (GU-122)

Requirements (Q1 to Q12) and design approved (2026-12-24). One numbered task at a time, then stop for Rob's review.
Three PRs (Q12), not stacked: part 1 on `ui/gu-122-recent-starred` (with this spec); after Rob merges it, part 2 on
`ui/gu-122-starred` from the new `main`; after that merge, part 3 on `ui/gu-122-recent` from `main`. Everything is in
`apps/ProjectTracker/`; no GroundUp `src/` change.

**Gap analysis:** design section 12 (G1 to G10), applied below. Also:
- No npm package is added; if one is, restart the dev server before e2e.
- Stop the API before a .NET build (locked files), and start it again before e2e; it applies the new migration at
  startup.
- The demo scripts are not kept working now (GU-171).

## Part 1: stars on the server

- [x] 1. The table and the data layer
  - [x] 1.1 `ProjectStar` entity; `ProjectTrackerDbContext` (table, unique and list indexes, cascade from `Project`)
  - [x] 1.2 The migration `AddProjectStars` (`dotnet ef migrations add`, Project Tracker's context only); check its SQL
  - [x] 1.3 `StarredProjectDto`, `ProjectStarMapper` (G1), `IProjectStarRepository` and `ProjectStarRepository` (list with
        the projects joined, oldest first; exists; count; add with a duplicate read as starred; remove)
  - [x] 1.4 `dotnet build`; the existing Project Tracker tests still pass

- [x] 2. The service, the API and the tests
  - [x] 2.1 `ProjectStarService` (design section 2): list with the read check, star (404, already starred, the limit),
        unstar; `STAR_LIMIT_REACHED` in `ProjectTrackerErrorCodes`
  - [x] 2.2 `StarsController` (`GET projects`, `PUT` and `DELETE projects/{projectId}`); `Program.cs` registrations
  - [x] 2.3 Unit tests `ProjectStarServiceTests`; integration tests `StarApiTests` (design section 2)
  - [x] 2.4 `dotnet build groundup.sln`; `dotnet test` for `GroundUp.Tests.Unit`, `GroundUp.Tests.Integration` and both
        Project Tracker test projects; web checks unchanged; the full e2e (the migration at startup)

## Part 2: star buttons, the sidebar and the Starred page

- [x] 3. The web side of stars
  - [x] 3.1 `api/stars.ts`; `starsQuery.ts` (query by organization, the optimistic toggle, `useIsStarred`); Vitest for the
        keys and the optimistic list (add at the end, remove, undo)
  - [x] 3.2 The `star` color (G5): `tokens.ts` both schemes, `theme.ts` types, `theme.test.ts` pairs
  - [x] 3.3 `StarButton` with its names, `aria-pressed`, tooltip and the error `Snackbar` (G3)
  - [x] 3.4 `sidebarProjects()` (design section 5) and its Vitest
  - [x] 3.5 `tsc`, `eslint`, Vitest green

- [x] 4. The buttons in place, the Starred page, e2e
  - [x] 4.1 `ProjectHeader`: the star beside the name; `SidebarProjects`: Star project / Remove star first in ÃƒÆ’Ã†â€™Ãƒâ€ Ã¢â‚¬â„¢ÃƒÆ’Ã¢â‚¬Â ÃƒÂ¢Ã¢â€šÂ¬Ã¢â€žÂ¢ÃƒÆ’Ã†â€™ÃƒÂ¢Ã¢â€šÂ¬Ã…Â¡ÃƒÆ’Ã¢â‚¬Å¡Ãƒâ€šÃ‚Â¢ÃƒÆ’Ã†â€™Ãƒâ€ Ã¢â‚¬â„¢ÃƒÆ’Ã¢â‚¬Å¡Ãƒâ€šÃ‚Â¢ÃƒÆ’Ã†â€™Ãƒâ€šÃ‚Â¢ÃƒÆ’Ã‚Â¢ÃƒÂ¢Ã¢â€šÂ¬Ã…Â¡Ãƒâ€šÃ‚Â¬ÃƒÆ’Ã¢â‚¬Â¦Ãƒâ€šÃ‚Â¡ÃƒÆ’Ã†â€™ÃƒÂ¢Ã¢â€šÂ¬Ã…Â¡ÃƒÆ’Ã¢â‚¬Å¡Ãƒâ€šÃ‚Â¬ÃƒÆ’Ã†â€™Ãƒâ€ Ã¢â‚¬â„¢ÃƒÆ’Ã‚Â¢ÃƒÂ¢Ã¢â‚¬Å¡Ã‚Â¬Ãƒâ€¦Ã‚Â¡ÃƒÆ’Ã†â€™ÃƒÂ¢Ã¢â€šÂ¬Ã…Â¡ÃƒÆ’Ã¢â‚¬Å¡Ãƒâ€šÃ‚Â¢ÃƒÆ’Ã†â€™Ãƒâ€ Ã¢â‚¬â„¢ÃƒÆ’Ã¢â‚¬Â ÃƒÂ¢Ã¢â€šÂ¬Ã¢â€žÂ¢ÃƒÆ’Ã†â€™ÃƒÂ¢Ã¢â€šÂ¬Ã…Â¡ÃƒÆ’Ã¢â‚¬Å¡Ãƒâ€šÃ‚Â¢ÃƒÆ’Ã†â€™Ãƒâ€ Ã¢â‚¬â„¢ÃƒÆ’Ã¢â‚¬Å¡Ãƒâ€šÃ‚Â¢ÃƒÆ’Ã†â€™Ãƒâ€šÃ‚Â¢ÃƒÆ’Ã‚Â¢ÃƒÂ¢Ã¢â€šÂ¬Ã…Â¡Ãƒâ€šÃ‚Â¬ÃƒÆ’Ã¢â‚¬Â¦Ãƒâ€šÃ‚Â¡ÃƒÆ’Ã†â€™ÃƒÂ¢Ã¢â€šÂ¬Ã…Â¡ÃƒÆ’Ã¢â‚¬Å¡Ãƒâ€šÃ‚Â¬ÃƒÆ’Ã†â€™Ãƒâ€ Ã¢â‚¬â„¢ÃƒÆ’Ã‚Â¢ÃƒÂ¢Ã¢â‚¬Å¡Ã‚Â¬Ãƒâ€¦Ã‚Â¡ÃƒÆ’Ã†â€™ÃƒÂ¢Ã¢â€šÂ¬Ã…Â¡ÃƒÆ’Ã¢â‚¬Å¡Ãƒâ€šÃ‚Â¢ÃƒÆ’Ã†â€™Ãƒâ€ Ã¢â‚¬â„¢ÃƒÆ’Ã¢â‚¬Â ÃƒÂ¢Ã¢â€šÂ¬Ã¢â€žÂ¢ÃƒÆ’Ã†â€™ÃƒÂ¢Ã¢â€šÂ¬Ã…Â¡ÃƒÆ’Ã¢â‚¬Å¡Ãƒâ€šÃ‚Â¢ÃƒÆ’Ã†â€™Ãƒâ€ Ã¢â‚¬â„¢ÃƒÆ’Ã¢â‚¬Å¡Ãƒâ€šÃ‚Â¢ÃƒÆ’Ã†â€™Ãƒâ€šÃ‚Â¢ÃƒÆ’Ã‚Â¢ÃƒÂ¢Ã¢â€šÂ¬Ã…Â¡Ãƒâ€šÃ‚Â¬ÃƒÆ’Ã¢â‚¬Â¦Ãƒâ€šÃ‚Â¡ÃƒÆ’Ã†â€™ÃƒÂ¢Ã¢â€šÂ¬Ã…Â¡ÃƒÆ’Ã¢â‚¬Å¡Ãƒâ€šÃ‚Â¬ÃƒÆ’Ã†â€™Ãƒâ€ Ã¢â‚¬â„¢ÃƒÆ’Ã‚Â¢ÃƒÂ¢Ã¢â‚¬Å¡Ã‚Â¬Ãƒâ€¦Ã‚Â¡ÃƒÆ’Ã†â€™ÃƒÂ¢Ã¢â€šÂ¬Ã…Â¡ÃƒÆ’Ã¢â‚¬Å¡Ãƒâ€šÃ‚Â¢, the
        small star on a starred row, the new order; `ProjectsPage`: the star on each row (G4); Delete project
        invalidates the stars
  - [x] 4.2 `StarredPage` and `routes/$org/starred.tsx` (design section 6)
  - [x] 4.3 `e2e/recent-starred.spec.ts` (PR 2 part, design section 10) and its helpers
  - [x] 4.4 `TESTING.md` (G7), `e2e/README.md`
  - [x] 4.5 All suites green; screenshots of the header star, the sidebar, the Projects page and the Starred page in both
        schemes and on a phone

## Part 3: Recent

- [x] 5. The recent store
  - [x] 5.1 `features/recent/recentStore.ts` (design section 7): projects and issues, `viewedAt`, 20 kept, old entries
        read, clear; `recentProjects.ts`'s importers and tests move (G6)
  - [x] 5.2 `timeAgo.ts` and its Vitest
  - [x] 5.3 Recording issues in `IssuePage` and the side panel (G9)
  - [x] 5.4 `tsc`, `eslint`, Vitest green; the full e2e (the sidebar and quick search's recent projects unchanged)

- [x] 6. The Recent page and quick search
  - [x] 6.1 `RecentPage` and `routes/$org/recent.tsx` (design section 8): two sections, Viewed times, Clear recent with
        its dialog, forgetting a 404 issue
  - [x] 6.2 Quick search's Recent group with issues (design section 9) and its Vitest
  - [x] 6.3 All suites green; screenshots of the Recent page and quick search's Recent group in both schemes

- [x] 7. e2e, docs and the end of the story
  - [x] 7.1 `e2e/recent-starred.spec.ts` (PR 3 part): opening issues fills Recent newest first; quick search shows them;
        Clear recent empties the page, the sidebar's recent part and quick search's group
  - [x] 7.2 `TESTING.md` (Recent), `e2e/README.md`, `BUILD_PHASES.md` (G10)
  - [x] 7.3 Full checks; screenshots; Jira: GU-122 comment; the PR
