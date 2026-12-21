# Requirements: My issues on the For you page (GU-92D)

The last part of GU-92 (issues in Project Tracker). 92A built the Issue and its API, 92C the project's issue list, the issue's page and Create, 92B the column filters. 92D lists the issues assigned to the person across the organization's projects they may read, on the organization's home page, For you. It also shows a nested property (the project's name) sorted and filtered on an issue list.

**Today:**
- Issues are listed one project at a time (`GET /api/projects/{id}/issues`); each read checks `projects.issues.read` in that project through `ProjectAccess.CanAsync` (the key at the project, or `auth.scopes.delegate` in the organization). Projects are Private, Limited or Open, and organization roles can count in a project through its implicit roles (GU-116).
- `IssueDto` has the project's id and the key (`WEB-12`), not the project's name. The issue list's field map has no project field.
- The Issues table has an index on (TenantId, AssigneeId), added in 92A for 92D.
- For you (`/{org}/for-you`) shows the first-project card and a placeholder. The sidebar's Recent and Starred are placeholders (GU-122).

## Decisions (backlog review and design discussion with Rob, 2026-12-21)

| # | Decision |
|---|---|
| D1 | **An organization-wide list,** `GET /api/issues` with `FilterParams`, returning only issues the caller may read. My issues is that list for the caller. It can grow into an organization-wide search later. |
| D2 | **An assignee is required** (`filters[assigneeId]` or `multiValueFilters[assigneeId]`, at most 20 people, not only Unassigned): the list finds the projects holding those people's issues, checks `projects.issues.read` in each (`ProjectAccess.CanAsync`), and filters to the allowed projects in SQL. Without one: `400 ASSIGNEE_REQUIRED`. |
| D3 | **Anyone's issues may be asked for:** the caller still sees only issues in projects they may read, so nothing new is revealed. |
| D4 | **The current organization's projects only,** not those of organizations under it (the tenant filter already does this). |
| D5 | **`IssueDto.ProjectName`** from `i.Project.Name`, in every read; the field map's `projectName` sorts and filters on it (nested). |
| D6 | **Newest update first** (`UpdatedAt`, or `CreatedAt` for an issue never updated) on the organization-wide list; the project list keeps newest created first. |
| D7 | **For you is the page:** an "Assigned to me" list on the shared `ListTable`; no separate My issues page. The first-project card stays when the organization has no projects. |
| D8 | **Columns:** Key, Project, Type, Title, Status, Priority, Due, Flagged, Updated; no Assignee (always the person). Filters as on the issue list, plus Project (contains). All statuses by default. |
| D9 | **A row opens the issue's page** (`/{org}/browse/KEY`), not a section beside the list. |
| D10 | **Two PRs:** the API; the page, e2e and TESTING.md. |

## Requirements

### Requirement 1: The organization-wide list (API)

1. `GET /api/issues` takes `FilterParams` (the issue list's fields, plus `projectName`) and returns a page of the current organization's issues.
2. It needs at least one person in `filters[assigneeId]` or `multiValueFilters[assigneeId]`, at most 20; an empty value (Unassigned) may be among them but not alone. Otherwise `400 ASSIGNEE_REQUIRED`, with a field error on `assigneeId`.
3. Only issues in projects where the caller holds `projects.issues.read` (by `ProjectAccess.CanAsync`) are returned; others are left out of the rows and the total, as if they did not exist.
4. The permission is checked once per project that holds an issue of the people asked for, never for the organization's other projects.
5. Newest update first unless sorted; sorting and filtering as on the project's list, and by `projectName`.
6. Without an organization (a session with no tenant): `403 TENANT_REQUIRED`, as the other organization lists.
7. The four pagination headers, and the cap of 100 per page.

### Requirement 2: The project's name on an issue (API)

1. `IssueDto.ProjectName` is the project's current name, in every issue read (both lists and one issue).
2. `projectName` sorts and filters (contains, exact, several values) through `i.Project.Name`.

### Requirement 3: For you (web)

1. For you shows "Assigned to me": the person's issues across the organization's projects they may read, on `ListTable`, with the columns of D8.
2. The view is in the address (`/{org}/for-you?status=0,1&project=web&sort=…`) as on the issue list; filters Type, Title, Status, Priority, Project (contains), Due, Flagged, Updated; page size; chips.
3. A row opens the issue's page, `/{org}/browse/KEY`.
4. With no projects, the first-project card shows as today (and the list is not shown). With projects and nothing assigned: "No issues are assigned to you."
5. On an organization's own host the page works the same (`/for-you`).

### Requirement 4: Access changes

1. An issue reassigned to someone else leaves the list on the next request.
2. A project the person can no longer read (made Private without them, or they were removed) leaves the list on the next request, rows and total.
3. An issue in a project the person never could read never appears, even when it is assigned to them.

### Requirement 5: Tests and the manual guide

1. Unit: `IssueService` checks `CanAsync` once per project holding the assignee's issues, not for other projects; the 400 cases.
2. Integration (Project Tracker): the list across two projects; a Private project the caller cannot read left out (rows and total); a reassigned issue leaves; `projectName` sort and contains; the 400 without an assignee; another organization's issues never show.
3. e2e: For you lists issues from two projects with the Project column; a Project filter; a row opens the issue's page.
4. TESTING.md: a Part 14 step for For you (14.10).

## Out of scope

Recent and Starred (GU-122); "Worked on"; an organization-wide issue search without an assignee; issues of organizations under the current one; the section beside the list on For you.
