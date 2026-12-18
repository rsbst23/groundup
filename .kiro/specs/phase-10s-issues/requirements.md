# Requirements: Issues, first part (GU-92A and GU-92C)

Last story of Project Tracker's first round (GU-114). The order agreed on 2026-12-17: **92A** (the Issue and its API) and **92C** (working with issues in the web app) now, before logging (GU-123) and enterprise organizations (GU-69); **92B** (column filters in the list header) and **92D** (My issues) come after, with their own spec.

Purpose (Rob): the sample proves that GroundUp works with as little app code as possible. It is not a Jira clone. Where a choice is between a Jira feature and less code, less code wins, unless it exercises a GroundUp feature.

What GroundUp gets exercised by this part: tenant-scoped repositories with soft delete and audit fields, the list pipeline (sort, search, paging, multi-value filters), field errors, the permission check at a scope (with implicit roles), the built-in role seam (Project Member gains keys), entity events on the event bus, and project keys with aliases.

## Decisions

| # | Decision |
|---|---|
| D1 | **Issue key** `WEB-12`: the project's key and a number that counts up per project, allocated atomically, never reused (a deleted issue keeps its number). When the project's key changes, the issue shows the new key, and `OLD-12` still opens it through the project's key aliases (GU-113). |
| D2 | **Fields**: title (required), description, type (Task, Bug, Story, Epic), status (To Do, In Progress, Done), priority (Highest, High, Medium, Low, Lowest), assignee, reporter, estimate (hours), story points, due date, flagged. Created and updated come from the audit fields. Type, status and priority are numbers on the wire with label tables in the web app. Workflow, labels, parents, comments and attachments are out. |
| D3 | **Assignee**: only an Active explicit member of the project (someone on its Members page). People who can open it through the access level only cannot be assigned until they are added. The issue keeps the assignee's and reporter's display name as it was when set, so lists need no lookups and a former member's name still shows. |
| D4 | **Reporter**: the person who created the issue, set by the server, not changeable. |
| D5 | **Soft delete**: a deleted issue is hidden everywhere (lists, by key, counts) and its number stays used. No restore screen. Deleting a project deletes its issues for good. |
| D6 | **Permission keys** (module `projects`, resource `issues`): `projects.issues.read`, `create`, `update`, `delete`. **Project Viewer** reads; **Project Member** reads, creates and updates; **Project Admin** (the level's Admin) also deletes; a custom role can be given any of them. |
| D7 | **Authorization in the service**, at the issue's project, as for projects: the key at the project, or `auth.scopes.delegate` in the organization. Not found and not allowed to read are the same 404. |
| D8 | **People in a scope** (framework, `IScopePeopleService`): the scope's explicit Active members as id and display name (no email), for anyone who may open the scope. Used for the assignee choices. |
| D9 | **Retire** the sample's Customers, Orders and TodoItems (entities, API, tests, migrations folded into a new one). The app's tests of filtering, paging and soft delete move to Issue; the framework's own tests stay on the test host. |
| D10 | **Addresses**: the project's list `…/projects/WEB/issues`, with `?selectedIssue=WEB-12` when an issue is open beside it; the full page `/{org}/browse/WEB-12` (on an organization's own host `/browse/WEB-12`). A key that does not exist, or an issue the person may not open, is "does not exist". |
| D11 | **The list layout** (92C) is Jira's: opening an issue opens a section of the page that slides out to the right of the list, which narrows (not an overlay, not a dialog). On a narrow screen the section takes the full width. Closing it gives the list its width back. |
| D12 | **Editing**: the section and the full page show the fields as one form with **Save** and **Cancel** (not Jira's save-on-blur), the audit fields, and each field error under its field. |
| D13 | **Create**: a dialog, as Jira's. From the top bar's **Create** it asks for the project first (the projects the person may create issues in); from a project's list the project is set. After creating, the list shows the new issue with it open beside the list. |
| D14 | **Page size cap stays 100** (the framework's). |

## Requirements

### Requirement 1: The Issue

1. An issue belongs to one project of one organization. Its number is unique in the project and is assigned when it is created: one more than the highest number the project has given, even if that issue was deleted.
2. Two issues created at the same moment in one project get different numbers; a unique index on (project, number) holds even if the allocation is bypassed.
3. Title: 1 to 255 characters after trimming. Description: up to 10,000. Estimate: 0 to 10,000 hours, one decimal place. Story points: 0 to 1,000, whole numbers. Due date: a date without a time. Each validation failure names its field.
4. Type defaults to Task, status to To Do, priority to Medium, flagged to off, assignee to none.
5. The assignee must be an Active explicit member of the issue's project when it is set; otherwise 400 with the field error on `assigneeId`. An assignee who later leaves the project stays on the issue with their name.
6. Creating, changing and deleting an issue publishes `EntityCreatedEvent`, `EntityUpdatedEvent`, `EntityDeletedEvent` for it on the event bus (as the base service does).

### Requirement 2: Who may do what

1. Reading a project's issues or one issue needs `projects.issues.read` at its project; creating needs `create`; changing needs `update`; deleting needs `delete`. Each also passes with `auth.scopes.delegate` in the organization.
2. Someone who may not read the project's issues gets 404 for an issue and for the project's list, whatever the scope their request names.
3. Project Viewer, Project Member and Project Admin hold the keys of D6 after the next start, with no data migration (the built-in role seeder keeps the roles equal to their definitions).
4. Issues of one organization are never visible from another, nor issues of a project from a person who may not open it.

### Requirement 3: The API

1. `GET /api/projects/{projectId}/issues`: a page of the project's issues. Sort by key (by number), title, type, status, priority, assignee, updated, created, due date; search title and key; filters on type, status, priority, assignee and flagged, one or several values (the framework's `FilterParams`). Default order: newest first. The four pagination headers.
2. `GET /api/issues/{key}`: one issue by its key, `WEB-12` or `web-12`, or an old project key's form. The answer carries the current key.
3. `POST /api/projects/{projectId}/issues`: create; 201 with the issue.
4. `PUT /api/issues/{key}`: change title, description, type, status, priority, assignee, estimate, story points, due date, flagged. The reporter and the number cannot change.
5. `DELETE /api/issues/{key}`: soft delete.
6. `GET /api/projects/{projectId}/people`: the assignee choices (D8), sorted by name, searchable, paged.
7. Every error is an `OperationResult` with field errors where a field is at fault; page sizes above 100 are capped at 100 (the API's rule).

### Requirement 4: The framework's people service

1. `IScopePeopleService.ListAsync(scope, filter)`: the scope's Active explicit members, id and display name, sorted by name, searched by name, paged. Needs only that the caller may enter the scope.
2. It never returns email addresses or people who hold a role only through an implicit role.
3. Tested on the framework's test host (teams).

### Requirement 5: Retiring the old sample data

1. Customers, Orders and TodoItems are gone from the API, the database (a migration drops their tables), the tests and the docs. The integration tests they carried (tenant isolation, filtering, sorting, paging, soft delete, field errors, the 100 cap over HTTP) exist for Issue.
2. Nothing in the web app used them.

### Requirement 6: The list, the section and the full page (92C)

1. The project's **Issues** page lists its issues with columns key, type, title, status, priority, assignee, updated: sortable, searchable (title and key), paged, on the existing `ListTable`. Its view is in the address.
2. Clicking a row opens the issue in the section beside the list (D11) and adds `?selectedIssue=WEB-12`. The address opens the same view when copied. Closing removes it.
3. The section and the full page `/{org}/browse/WEB-12` show the issue: its key and title, the fields in one form (D12), the reporter, created and updated with who and when. Saving shows field errors under their fields. A person without `update` sees the fields disabled with the reason; **Delete** needs `delete` and asks to confirm.
4. An old key in the full page's address is replaced by the current one.
5. **Create** (D13): the top bar's **Create** is enabled (today it is a placeholder); the project's list has its own **Create**. The dialog asks for title (required), type, priority, assignee, description; the rest is set later.
6. The assignee choice lists the project's explicit members (D8), searched by name.

### Requirement 7: Tests and documentation

1. Unit tests: the number allocation's rules, validation, the service's order of steps, permission refusals.
2. Integration tests (app, real permissions): numbers in order and under concurrency, never reused after a delete; key aliases; who may read, create, change and delete (Viewer, Member, Admin, a custom role, someone with no role, another organization); assignee rules; soft delete hidden everywhere; events published; list sort, search, filters, paging and headers; the project's delete removes its issues.
3. Framework tests for `IScopePeopleService`.
4. Web unit tests (label tables, the selected-issue address, the form's changes) and e2e (TESTING.md Part 14: create from the top bar and from the list, the section, the full page, an old key, a Viewer cannot change, a field error).
5. TESTING.md Part 14 "Issues" (Sample data and Diagnostics move to 15 and 16), ARCHITECTURE.md (the people service; the sample's last data), BUILD_PHASES.md.

## Not in this part

- Column filters in the list header and filter chips (92B), My issues and For you (92D).
- Recent and Starred (GU-122), parent issues, labels, comments, attachments, boards, workflows.
- Optimistic concurrency (GU-124): two saves of the same issue, the last one wins for now.
