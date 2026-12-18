# Design: Issues, first part (GU-92A and GU-92C)

Requirements: `requirements.md` (approved). One framework addition (section 2); everything else is Project Tracker. Less app code wins over Jira likeness (Rob).

## 1. What exists

- `GroundUpDbContext` sets audit fields and turns deletes into soft deletes for `ISoftDeletable`, with a global query filter. `BaseTenantRepository` filters by tenant; the list pipeline (`ListFieldMap`, `FilterParams`) does sort, search, filters, paging, the 100 cap.
- `BaseService` validates with FluentValidation and publishes `EntityCreatedEvent`, `EntityUpdatedEvent`, `EntityDeletedEvent`.
- `ProjectService` checks permissions itself (`CanAsync`: the key at the project, or `auth.scopes.delegate` in the organization; 404 when the person may not read).
- `ProjectKeyHistory` maps every key a project has had to the project.
- `ScopeEntryRule` (internal to the auth services) answers "may this user enter this scope"; `IMembershipRepository.ListAtAsync` lists a scope's members.
- Web: `ListTable`, `listSearch` (the view in the address), `fieldErrorsFor`, `ErrorPanel`, the project route (`/$org/projects/$key`, resolving keys and aliases and entering the scope), `useProjectCan`, the disabled top-bar **Create**, and the Issues placeholder page.

## 2. Framework: the people of a scope (D8)

`GroundUp.Auth.Services.Scopes.IScopePeopleService`:

```csharp
Task<OperationResult<PaginatedData<ScopePersonDto>>> ListAsync(ScopeRef scope, FilterParams filter, CancellationToken ct = default);
Task<OperationResult<ScopePersonDto?>> FindAsync(ScopeRef scope, Guid userId, CancellationToken ct = default);
public sealed record ScopePersonDto(Guid UserId, string DisplayName);
```

- Both need a signed-in caller who may enter the scope (`ScopeEntryRule`, the same answer as the scope picker); otherwise 404 `SCOPE_NOT_FOUND`.
- `ListAsync`: Active explicit memberships at the scope, sorted by display name, searched by display name, paged (the members repository's `ListAtAsync` with a `status` filter, projected to id and name; no email). `FindAsync` answers whether one user is an Active explicit member, for validation.
- Display name falls back to the email's part before `@` when a user has none, so the email itself is never sent.
- Registered with the other scope services. Tests on the test host's teams.
- **Built in task 1:** also exposed over HTTP as `GET /api/scopes/{levelKey}/{scopeId}/people` (with an overload `ListAsync(levelKey, scopeId, filter)`), so the framework's integration tests use it and the web app's assignee picker calls it directly. The app's own `GET /api/projects/{projectId}/people` (R3.6) is therefore not needed and is dropped.

## 3. Data (Project Tracker)

```
Issue : BaseEntity, ITenantEntity, IAuditable, ISoftDeletable
  ProjectId, Number (int), Title, Description, Type, Status, Priority,
  AssigneeId?, AssigneeName?, ReporterId, ReporterName,
  EstimateHours (decimal(7,1)?), StoryPoints (int?), DueDate (DateOnly?), IsFlagged
enum IssueType { Task, Bug, Story, Epic }          // 0..3
enum IssueStatus { ToDo, InProgress, Done }        // 0..2
enum IssuePriority { Highest, High, Medium, Low, Lowest } // 0..4, Medium the default
Project.LastIssueNumber (int, 0)
```

- Unique index (ProjectId, Number), including deleted rows (the soft-delete filter does not apply to indexes), so a number is never reused. Index (ProjectId, Status), (TenantId, AssigneeId) for 92D.
- `Issue.Project` navigation, `OnDelete(Cascade)`: deleting a project removes its issues for good (D5).
- Fluent API in `ProjectTrackerDbContext`, as the other app entities.
- **Number allocation** (D1, R1.1, R1.2): in one transaction, `ExecuteUpdateAsync` adds 1 to `Project.LastIssueNumber` (the row is locked until commit, so concurrent creates in a project wait), the new value is read, the issue is inserted, and the transaction commits. EF-only code, no provider SQL. The unique index is the safety net. Lives in `IssueRepository.AddWithNumberAsync`.
- **Key**: not stored. The DTO's `Key` is `{project's current key}-{number}`, projected in the list query by joining the project. `GET /api/issues/{key}` parses `KEY-12` (case-insensitive), finds the project through `ProjectKeyHistory` in the tenant (old keys included), then the issue by number.
- One migration `Issues`: creates the table, adds `LastIssueNumber`, and drops `TodoItems`, `Customers`, `Orders` (D9).

## 4. Permission keys and roles (D6)

`ProjectPermissionKeys` gains `IssuesRead`, `IssuesCreate`, `IssuesUpdate`, `IssuesDelete` (`projects.issues.*`), each `create`, `update`, `delete` requiring `read`, with descriptions and translator notes. `ProjectTrackerBuiltInRoles`: Viewer `projects.projects.read`, `projects.issues.read`; Member those plus `projects.issues.create`, `update`. Project Admin needs nothing (the level's Admin). The web's `ProjectPermissionKeys` and the key tests follow.

## 5. Service and API

**Shared access check.** `ProjectAccess` (app, internal): `CanAsync(key, projectId)` (the rule of `ProjectService.CanAsync`, moved here) and `DeniedAsync<T>(key, projectId)` (404 without read, 403 naming the key otherwise). `ProjectService` uses it too; behavior unchanged.

**`IssueService : BaseService`** (the security boundary):

| Method | Steps |
|---|---|
| `ListAsync(projectId, filter)` | project exists in the tenant, `issues.read` there, list |
| `GetAsync(key)` | parse, find, `issues.read` at its project (404 otherwise) |
| `CreateAsync(projectId, dto)` | `issues.create`; validate; assignee check; reporter = current user (id, name from `ICurrentUser`); number; save; event |
| `UpdateAsync(key, dto)` | find; `issues.update`; validate; assignee check when it changed (name refreshed then); save; event |
| `DeleteAsync(key)` | find; `issues.delete`; soft delete; event |

Assignee check: `IScopePeopleService.FindAsync(project scope, assigneeId)`; not a member is `FieldFailure("assigneeId", …)`. The reporter's name comes from the current user's display name (or the email's part before `@`).

**Repository** `IssueRepository : BaseTenantRepository<Issue, IssueDto>`, `IIssueRepository` with `AddWithNumberAsync`, `FindByNumberAsync(projectId, number)`, and the list with a `ListFieldMap`:

| Field | Sort | Filter | Search |
|---|---|---|---|
| key | by number | | key text (`KEY-12` or `12`) |
| title | yes | | yes |
| type, status, priority | yes | one or several values | |
| assigneeId | by assignee name | one or several values | |
| isFlagged | | yes | |
| updatedAt, createdAt, dueDate | yes | min/max | |

Default order: created, newest first; tie-breaker id.

**`IssuesController`** (thin): the routes of R3. `GET /api/issues/{key}` and the writes by key; the list, create and people under `/api/projects/{projectId}`. Pagination headers on lists.

**Validator** `IssueDtoValidator` (R1.3) in the app's Validators.

## 6. Retiring the old sample data (D9)

Delete the Customer, Order and TodoItem entities, DTOs, mappers, repositories, services, validators and controllers, their registrations in `Program.cs`, and their tests (`TodoItem*Tests`, `SampleDataApiTests`). Their checks are rewritten for Issue in `IssueListApiTests` (filters, multi-value, sorting, paging, the 100 cap, headers), `IssueApiTests` (tenant isolation, soft delete, field errors). `CorrelationIdTests` and `SwaggerEndpointTests` point at an endpoint that still exists. ARCHITECTURE.md and the API guide drop the Orders example of `[RequiresPermission]` and `AddAuthorized`, which the framework's tests and the settings admin service still show.

## 7. Web (92C)

- **API and types:** `api/issues.ts` (list, get, create, update, delete, people), `IssueDto`, the label tables `issueLabels.ts` (type, status, priority).
- **List page** `…/projects/$key/issues`: `ListTable` with key, type, title, status, priority, assignee, updated; sort, search, paging in the address (`listSearch` extended with `selectedIssue`). **Create issue** button (enabled by `issues.create`, `useProjectCan`).
- **Slide-out section** (D11): the page is a two-column flex row; when `selectedIssue` is set the right column (`IssueDetail`) opens at 40 % width with a slide transition, the list keeps the rest; under the `md` breakpoint it takes the full width and the list is hidden. A close button removes `selectedIssue` (history entry, so Back reopens it). The row of the open issue is selected.
- **`IssueDetail`** (used by the section and the full page): key and title at the top, the fields in one form (D12: Save, Cancel, field errors under fields via `fieldErrorsFor`), reporter, created and updated (who and when), **Delete** with a confirmation (needs `issues.delete`), and **Open in full page** in the section. Without `issues.update` the fields are disabled with the reason.
- **Full page** route `/$org/browse/$issueKey`: splits the key, resolves the project with the existing project resolution (old keys included), enters the project's scope, loads the issue; a different stored key replaces the address (as projects do). Not found shows "does not exist, or you cannot open it".
- **Create dialog** (D13, R6.5): project (preset from the list; from the top bar the current project, else the most recent one, chosen among the projects the person may open, with **Create** disabled and the reason when the project's session lacks `issues.create`), title, type, priority, assignee (`people` with a search), description. After creating: the project's list with the new issue open beside it.
- **Top bar:** **Create** enabled, opening the dialog; disabled (with the reason) outside an organization.
- **Assignee picker:** an Autocomplete over `GET …/people?searchTerm=`, debounced.

## 8. Tests

- **Framework unit and integration:** `IScopePeopleService` (members only, Active only, no email, no implicit-role holders, refused for someone who may not enter, search and paging).
- **App unit:** `IssueService` order of steps and refusals (NSubstitute), validator rules, key parsing (`WEB-12`, `web-12`, bad forms).
- **App integration (auth factory):** numbers 1, 2, 3; ten parallel creates get ten different numbers; a deleted number is not reused; `OLD-12` after a key change; Viewer reads only, Member creates and updates, Admin deletes, a custom role, no role is 404, another organization is 404; assignee must be a member (field error), a Limited-only person cannot be assigned; soft delete hidden from list, by key and counts; events published (a test handler); list filters, sort by key as numbers, search by key, paging, the 100 cap, headers; deleting the project removes its issues.
- **Web unit:** label tables, the selected-issue search round trip, the form's changed fields, key splitting.
- **e2e** `issues.spec.ts` (TESTING.md Part 14): create from the list and from the top bar; the section opens beside the list and the address carries it; the full page; an old project key's issue address; a field error; a Viewer sees the fields disabled; a Member cannot delete.

## 9. Pull requests

1. **92A-1:** the framework's `IScopePeopleService` with its tests; retire Customers, Orders, TodoItems (and their tests; the drop is in this PR's migration). About 45 files, mostly deletions.
2. **92A-2:** the Issue (entity, migration, keys and roles, `ProjectAccess`, repository, service, validator, controller) and its unit and integration tests.
3. **92C:** the web app (list, section, full page, Create, top bar), TESTING.md Part 14, e2e, docs.

Each PR leaves the suites green.

## 10. Gap analysis

Checked against the code after the design was approved.

| # | Finding | Handling |
|---|---|---|
| G1 | `CreatedBy` and `UpdatedBy` hold user ids, not names (`AuditableInterceptor`), so "updated by whom" needs a lookup the requirement did not plan. | The issue shows "Created by {reporter name} on {date}" and "Updated {date}". Showing who updated waits for Audit (GU-39), which records it with names. R6.3 is read that way. |
| G2 | The number allocation uses an explicit transaction. If the app's context ever enables connection retries, an explicit transaction must run inside the execution strategy. | `AddWithNumberAsync` runs in `Database.CreateExecutionStrategy().ExecuteAsync(...)`, as `AuthDbContextUnitOfWork` does. |
| G3 | `WebPermissionKeysTests` names web keys `"Projects" + constant name`, which would give `ProjectsIssuesRead`. | The C# constants are renamed to their web names (`ProjectsRead`, `IssuesRead`, …) and the test compares names directly. |
| G4 | `CorrelationIdTests` calls `/api/todoitems`; `SwaggerEndpointTests` expects `/api/Customers`, `/api/Orders`, `/api/TodoItems`. | Retargeted in PR 1: the correlation test to `/api/projects` (it needs no data), Swagger to the issue routes in PR 2. |
| G5 | `browse` is already a reserved page word (`pageWords.json`), on both hosts. | Nothing to do. |
| G6 | Deleting a project relies on the database cascade for its issues. The cascade bypasses the soft-delete interceptor, which is what D5 wants (gone for good). | A test checks that no issue row is left. |
| G7 | Searching for `WEB-12` matches nothing in a text column (the key is not stored). | The repository reads a search term of the form `KEY-N` or `N` as "number = N" (the prefix is ignored: the list is already one project's), and any other term as a title search. |
| G8 | In a project's tab, `ITenantContext` is the project's organization (the request scope resolver runs it there), so `BaseTenantRepository`'s filter is the right one for issues. | A test lists issues from the project's scope and from the organization's. |
| G9 | The issue page needs the issue to belong to the project the request names, or a request in project A could read project B's issue in the same organization if the person may read B. | The service always checks the permission at the issue's own project, whatever the request's scope (as `ProjectService` does); a test reads B's issue from A's tab and gets it only with read at B. |
| G10 | `[RequiresPermission]` and `AddAuthorized` stay documented through the framework's own services (members, roles, policies, settings admin); the Orders sample was only one more example. | The API guide's Orders sections go; ARCHITECTURE.md needs no change. |
