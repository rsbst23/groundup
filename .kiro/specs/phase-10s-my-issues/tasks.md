# Tasks: My issues on the For you page (GU-92D)

Requirements and design approved (2026-12-21). One numbered task at a time, then stop for Rob's review.

**Gap analysis (applied below):**
- **The binder's dictionary keys are case-sensitive** (`filters[AssigneeId]` and `filters[assigneeId]` are two keys); the service reads `assigneeId` case-insensitively from both dictionaries, as the field map matches names, so a caller's casing does not decide whether the 400 applies.
- **Losing access "on the next request"** relies on the permission cache being keyed by the permission versions (GU-105), which a membership change or a project's access level change bumps; the integration test changes the access between two requests with no wait.
- **A person removed from a project** keeps the issues assigned to them (the assignee is not cleared); they leave the list because `CanAsync` fails, not because the issue changed. The test checks the issue is still assigned.
- **The viewer's id** arrives after the session loads; the list's query waits for it (`enabled`), so the first render does not send an assignee-less request (which would be a 400).
- **The shared columns refactor** touches the project's issue list; `e2e/issues.spec.ts` 14.1 to 14.9 must pass unchanged.
- **TESTING.md 14.10** needs Dana's issues in two projects: it creates a second project and one issue there assigned to Dana, so it runs right after 14.9.
- **Search across projects:** an old project key (`WS-2` after the key became `WEB`) is not matched by the search (current keys only); the issue's page still opens by its old key. Noted in the XML doc.

## PR 1: The API

- [x] 1. The organization-wide list
  - [x] 1.1 `IssueDto.ProjectName` (in `Row`; ignored by `IssueMapper`); `projectName` in the field maps
  - [x] 1.2 `IIssueRepository.ProjectsWithIssuesOfAsync` and `ListAcrossAsync` (the search across projects, newest update first)
  - [x] 1.3 `IssueService.ListAcrossAsync`: the people from `assigneeId`, `400 ASSIGNEE_REQUIRED`, the candidates, `CanAsync` per candidate, the page; `ProjectTrackerErrorCodes.AssigneeRequired`
  - [x] 1.4 `IssuesController`: `GET /api/issues` with the pagination headers
  - [x] 1.5 Unit tests (`IssueServiceTests`): the checks per candidate only, the 400 cases, the empty page
  - [x] 1.6 Integration tests (`IssueAcrossApiTests`, design §3)
  - [x] 1.7 All suites green; push
  - **Stop: Rob reviews PR 1. Open the PR.**

## PR 2: For you

- [x] 2. The page
  - [x] 2.1 `issueColumns.tsx` (the project's list unchanged on screen); `myIssueFilters.ts`; `listIssuesAcross` and `myIssuesQueryOptions` (waits for the viewer)
  - [x] 2.2 `ForYouPage` on `/$org/for-you`: the first-project card, "Assigned to me", rows open the issue's page
  - [x] 2.3 Vitest; e2e 14.10; TESTING.md 14.10
  - [x] 2.4 BUILD_PHASES.md: 92D done; tick this list
  - [x] 2.5 All suites green; push
  - **Stop: Rob reviews PR 2. Open the PR.**
- [ ] 3. After the merge: switch to main and pull; GU-92 to Done with a comment; GU-114's next story
