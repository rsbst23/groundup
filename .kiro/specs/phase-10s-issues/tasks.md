# Tasks: Issues, first part (GU-92A and GU-92C)
Requirements and design are approved (design section 10 is the gap analysis). One numbered task at a time: build, run the tests, commit, stop for review. PR boundaries are marked; each PR gets its own branch from main after the one before is merged (`phase-10/gu-92-people`, `phase-10/gu-92-issue`, `phase-10/gu-92-web`). The spec is on `phase-10/gu-92-issues-spec`.

Conventions for every task: file-scoped namespaces, XML docs on public types, `sealed` where it fits, NSubstitute for mocks, test names `Method_Scenario_Result`. Dev resets (`.\scripts\dev-reset.ps1 -Force`, start the API, `.\scripts\dev-setup.ps1`) are approved in tasks 2 and 4.

## PR 1: the people of a scope, and the old sample data retired (92A-1)
- [x] 1. `IScopePeopleService` (framework)
  - [x] 1.1 `ScopePersonDto`, `IScopePeopleService` (`ListAsync`, `FindAsync`), `ScopePeopleService` on `ScopeEntryRule` and `IMembershipRepository.ListAtAsync` (Active only, name only, the email's part before `@` when there is no name); registration
  - [x] 1.2 Unit tests (refusal for someone who may not enter, the name fallback, Active only)
  - [x] 1.3 Integration tests on the test host's teams (members only, no implicit-role holders, no email in the JSON of any answer, search and paging)
  - [x] 1.4 ARCHITECTURE.md: the service in the Scoped Access section
- [x] 2. Retire Customers, Orders and TodoItems
  - [x] 2.1 Delete their entities, DTOs, mappers, repositories, services, validators, controllers and registrations; the DbContext's configurations; a migration that drops the three tables
  - [x] 2.2 Delete `TodoItem*Tests` and `SampleDataApiTests`; retarget `CorrelationIdTests` to `/health` (it runs without the auth database, so `/api/projects` would not answer) and `SwaggerEndpointTests` to the endpoints that remain (G4)
  - [x] 2.3 The API guide's Orders and TodoItems sections; BUILD_PHASES.md note; a grep for `TodoItem`, `Customer`, `Order` over `apps/` and the docs (history entries aside)
  - [x] 2.4 Dev reset; all suites green
  - **Stop: Rob reviews PR 1. Open the PR.**

## PR 2: the Issue and its API (92A-2)
- [x] 3. Keys, roles and the shared access check
  - [x] 3.1 `ProjectPermissionKeys` constants renamed to the web names (G3) and `IssuesRead`, `IssuesCreate`, `IssuesUpdate`, `IssuesDelete` with their definitions; the web's `ProjectPermissionKeys`; `WebPermissionKeysTests` compares names directly
  - [x] 3.2 `ProjectTrackerBuiltInRoles`: Viewer and Member get the issue keys (D6)
  - [x] 3.3 `ProjectAccess` (`CanAsync`, `DeniedAsync`) and `ProjectService` on it; its tests unchanged and green
- [x] 4. The Issue
  - [x] 4.1 `Issue`, the three enums, `IssueDto`, mapper, Fluent API configuration (indexes, the cascade), `Project.LastIssueNumber`; migration `Issues`
  - [x] 4.2 `IIssueRepository`/`IssueRepository`: `AddAsync` numbers the issue in the execution strategy (G2; overriding the base method, so no create can skip the numbering), `FindByKeyAsync` (the project key, old keys included, and the number), the list with its `ListFieldMap` and the key search (G7); key parsing helper
  - [x] 4.3 `IssueDtoValidator`; `IssueService` (design section 5, the checks at the issue's own project, G9); `IssuesController`; registrations
  - [x] 4.4 Unit tests: key parsing, validator, service steps and refusals
  - [x] 4.5 Integration tests (design section 8): numbers and concurrency, aliases, who may do what, assignee rules, soft delete, events, list (filters, sort by number, search by key, paging, the 100 cap, headers), the project's delete (G6), the tenant context in a project's tab (G8), `SwaggerEndpointTests` lists the issue routes
  - [x] 4.6 Dev reset; all suites green
  - **Stop: Rob reviews PR 2. Open the PR.**

## PR 3: working with issues in the web app (92C)
- [x] 5. The list and the section
  - [x] 5.1 `api/issues.ts`, `IssueDto`, `issueLabels.ts`; the list page on `ListTable` with the view and `selectedIssue` in the address (the list's **Create issue** comes with its dialog in 6.2)
  - [x] 5.2 `IssueDetail` (form with Save and Cancel, field errors, created and updated as in G1, Delete with confirmation, disabled fields with the reason)
  - [x] 5.3 The slide-out section (D11): two columns, 40 % with a slide, full width under `md`, close keeps history
  - [x] 5.4 Web unit tests (labels, the search round trip, the form's changes)
- [x] 6. The full page and Create
  - [x] 6.1 Route `/$org/browse/$issueKey` (resolve the project from the key, old keys replaced, not found)
  - [x] 6.2 The Create dialog (project, title, type, priority, assignee with the people search, description); the top bar's **Create** enabled; after creating, the list with the new issue open
  - [x] 6.3 Web unit tests (key splitting, the dialog's project default)
- [x] 7. Walkthrough material
  - [x] 7.1 TESTING.md Part 14 "Issues" (Sample data and Diagnostics renumbered 15 and 16); e2e `issues.spec.ts`; the e2e README
  - [x] 7.2 ARCHITECTURE.md (Project Tracker's data), BUILD_PHASES.md; Jira comment on GU-92
  - [x] 7.3 All suites and e2e green
  - **Stop: Rob walks Part 14. Open the PR.**
  - **Result (2026-12-17, a Claude run from the Prerequisites recipes after a reset, and Rob's resize):** 14.1 to 14.8 pass. Not confirmed: 14.2 step 3's new tab, which showed "Loading WS-1…" when read. Fixed after the run:
    - The assignee list offered the current assignee whatever was typed; now it is shown only when its name matches.
    - The sidebar's **Create project** (and other buttons that check the organization's session) showed as refused for a Tenant Admin while a project page loaded; the project and issue routes now load the organization's session with the project's.
    - An organization's invitation and join link dialogs offered roles given only in projects (the API refused them); they offer the roles given at the scope's level.
    - Below a 1200 px window the list and the section overlapped; now the section takes the whole width there, and a table wider than its share scrolls inside its card.
  - The slow "does not exist" (14.5 step 3) is not a retry: the issue query never retries a 404, and the wait is the route resolving the project and entering its scope first.

## After the last merge
- [ ] 8. Switch to main and pull; GU-92 stays In Progress (92B and 92D follow after GU-69) with a comment; tick this list; delete merged branches; next: GU-123 (logging and telemetry).
