# Design: My issues on the For you page (GU-92D)

Requirements: `requirements.md` (D1 to D10, R1 to R5).

## 1. The API (PR 1)

**Endpoint.** `IssuesController`: `[HttpGet("issues")] ListAcross([FromQuery] FilterParams filter)` calls `IssueService.ListAcrossAsync` and adds the pagination headers, as the project's list does. It sits beside `GET /api/issues/{key}` (the routes do not overlap).

**`IssueService.ListAcrossAsync(FilterParams filter)`:**
1. **The people asked for**, from `filters` and `multiValueFilters` under the field `assigneeId` (the key matched case-insensitively, as the field map does). Each value is a GUID or empty (Unassigned). No GUID at all, more than 20 values, or a value that is neither: `400 ASSIGNEE_REQUIRED` with a field error on `assigneeId` (`ProjectTrackerErrorCodes.AssigneeRequired`, the message through `FieldFailure`).
2. **The candidate projects:** `IIssueRepository.ProjectsWithIssuesOfAsync(people)`, the distinct project ids of the organization's issues assigned to those people (tenant and soft-delete filtered; the (TenantId, AssigneeId) index).
3. **The allowed projects:** each candidate where `ProjectAccess.CanAsync(IssuesRead, projectId)` (R1.4: only candidates are checked; the permission service caches decisions per user and scope).
4. **The page:** `IIssueRepository.ListAcrossAsync(allowed, filter)`. With no allowed project, an empty page with the asked page size, without a query.

Unassigned among the people (R1.2) means the unassigned issues **of the candidate projects**: the list starts from the people's projects, so it never looks at every project. The controller's and the service's XML docs say so (ARCHITECTURE.md describes the framework, not the sample's issues; BUILD_PHASES.md records it).

**The repository** (`IssueRepository`):
- `ProjectsWithIssuesOfAsync(IReadOnlyCollection<Guid> people)`: `Query.Where(i => i.AssigneeId != null && people.Contains(i.AssigneeId.Value)).Select(i => i.ProjectId).Distinct()`.
- `ListAcrossAsync(IReadOnlyCollection<Guid> projects, FilterParams filter)`: `GetAllAsync(filter, q => q.Where(i => projects.Contains(i.ProjectId)), Row, AcrossOptions)`.
- **The search term** across projects: `WEB-12` (`IssueKeys.TryParse`) is that project's issue 12 (`i.Project.Key == key && i.Number == number`, the current key only); `12` alone is issue 12 of any of the projects; other text searches the title, as on the project's list.
- `AcrossOptions`: the project list's fields plus `projectName` (`SortAndFilter`, `i => i.Project!.Name`, D5); `DefaultOrder` `q.OrderByDescending(i => i.UpdatedAt ?? i.CreatedAt)` (D6); tie-breaker `i.Id`. The project list's `ListOptions` gains `projectName` too (harmless there, one project).

**The DTO** (D5): `IssueDto.ProjectName`, set in `Row` (`ProjectName = i.Project!.Name`). `IssueMapper` ignores it (`[MapperIgnoreSource]` and `[MapperIgnoreTarget]`, as `Key`). Every read already goes through `Row`; one-issue reads (`FindByKeyAsync`) too.

**No tenant** (R1.6): the repository's `HasTenant` check returns `TenantRequired` (403 `TENANT_REQUIRED`), as the other lists.

**Cost.** Two queries plus the permission checks: the candidates (indexed), then the page (count and rows). The checks are one per candidate project and cached; a person is assigned in a handful of projects.

## 2. The web app (PR 2)

**API:** `listIssuesAcross(state, userId, signal)` in `src/api/issues.ts`: `listPath('/api/issues', state, ISSUE_PAGE_SIZE, { filters: myIssueFilters, userId })` plus `multiValueFilters[assigneeId]={userId}` (the viewer, always). `myIssuesQueryOptions(organizationId, state, userId)` in `issuesQuery.ts`, under `issuesKey` so a create, change or delete refreshes it.

**Filters** (`src/features/issues/myIssueFilters.ts`): the issue list's filters without Assignee, plus `{ kind: 'contains', param: 'project', field: 'projectName', label: 'Project' }`.

**The page** (`src/features/forYou/ForYouPage.tsx`, the route `/$org/for-you` with `validateSearch: listSearchSchemaFor(myIssueFilters)`):
- The first-project card as today. When the organization has projects (the same `projectsPageQueryOptions(…, 1, 1, '')` the card reads), a `Paper` "Assigned to me" with `ListTable`:
  - columns Key, Project, Type, Title, Status, Priority, Due, Flagged, Updated (the issue list's renders, shared from a small `issueColumns.tsx`, so both lists look the same);
  - `columnFilters={myIssueFilters}`, the page size, the chips;
  - `searchLabel="Search title or key"`; `emptyText="No issues are assigned to you."`;
  - a row opens `issuePageHref([organization.scope, ...organization.chain], key)` with the router.
- `useListView(search, go, myIssueFilters)`, `usePageBack` as on the issue list. The viewer is `useSession().me.userId`.

**Shared columns.** `IssuesPage`'s column definitions move to `issueColumns.tsx` (each column a function of nothing, picked by name), so For you and the project's list share Key, Type, Title, Status, Priority, Due, Flagged and Updated; Project and Assignee are added where they apply. No visible change on the project's list.

## 3. Tests

- **Unit** (`IssueServiceTests`): `CanAsync` is called once for each candidate project and never for another; no person, only Unassigned, 21 people, a value that is not a GUID: `400 ASSIGNEE_REQUIRED` with the field; no allowed project: an empty page, no list query.
- **Integration** (`ProjectTracker.Tests.Integration`, a new `IssueAcrossApiTests`): issues of Dana in two projects listed together, newest update first, with `projectName`; a Private project Dana is not in, holding an issue assigned to her, left out of rows and total; the issue reassigned to someone else leaves; Dana removed from a project (or it made Private without her) leaves; `sortBy=projectName` and `containsFilters[projectName]`; `searchTerm=WEB-2` across projects; the 400s; another organization's issues never show; the pagination headers.
- **Vitest:** `myIssueFilters` in the address (`project=web`), and the request has the viewer as `multiValueFilters[assigneeId]`.
- **e2e** (`issues.spec.ts`, 14.10): Dana's issues in two projects on For you with their Project; the Project filter; a row opens the issue's page; Erin's For you does not list Dana's issues.
- **TESTING.md** 14.10.

## 4. The PRs

1. **The API** (§1): service, repository, DTO, controller, error code, unit and integration tests.
2. **For you** (§2): the page, the shared columns, Vitest, e2e and TESTING.md 14.10; BUILD_PHASES.md and GU-92 to Done after the merge.
