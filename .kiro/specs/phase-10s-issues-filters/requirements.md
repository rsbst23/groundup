# Requirements: Column filters in the shared list (GU-92B)

Part of GU-92 (issues in Project Tracker). 92A and 92C built the Issue, its API, the list with the section beside it, the full page and Create. 92B makes the one list component every table uses filter by column: a filter in each column header, chips for the active filters, a page size, and the whole view in the address. It also proves that filtering and sorting on a nested property work, through the API and in the app.

**Today:**
- **The API.** `FilterParams` carries exact (`filters`), contains, starts-with, ends-with, min and max, several values (`multiValueFilters`), a search term and the sort; `PaginationParams` caps the page size at 100. `BaseRepository` and `BaseTenantRepository` apply them through `QueryableListExtensions` and `ExpressionHelper`, which support dot paths (`Project.Name`) for every filter and the sort. A list with a `ListFieldMap` accepts only the fields it declares, by name, and silently ignores the rest. Nothing can match an empty value, so "Unassigned" cannot be asked for. The four `X-*` pagination headers are sent.
- **The issue list's fields.** Sorted and filtered: type, status, priority, updatedAt, createdAt, dueDate. Filtered: assigneeId, isFlagged. Sorted: key (by number), title, assigneeName. Searched: title, or the number for a key-shaped term.
- **Nested properties.** The members lists sort by `User.Email` and `User.DisplayName` through their field maps. No list filters on a nested property, and no test proves that one works.
- **The web app.** 14 pages use `ListTable`, which keeps the page, the sort, a search term and one status value in the address. Six have a Status dropdown above the table (issues, invitations, join links, members, member permissions (its "Effect"), role members); four have other filters above the table (settings, definitions, the policy editor, member permissions' module). The page size is fixed at 25. The issue list shows Key, Type, Title, Status, Priority, Assignee and Updated. Date fields use MUI's `TextField` with `type="date"` (the browser's date picker).

## Decisions (backlog review and design discussion with Rob, 2026-12-21)

| # | Decision |
|---|---|
| D1 | **One component.** The column filters, the chips and the page size are part of `ListTable`, so every table in the app looks and works the same. A page declares which columns filter and how. |
| D2 | **The address is one readable parameter per field** (`?status=0,1&priority=3&assignee=none,me&due=2027-01-01..2027-01-31&flagged=true`). One function in the web app turns it into `FilterParams`; all filtering and sorting stays in the base repositories, through each list's `ListFieldMap`. |
| D3 | **The six Status dropdowns move into their Status column's filter**, which takes several values. Filters that are not a column (the settings module, for example) stay above the table. |
| D4 | **The issue list** adds the Due and Flagged columns. Filters: Type, Status, Priority (several values), Assignee (a member, with Unassigned and Me), Title (contains), Updated and Due (a range), Flagged (on/off). Key has none (the search covers it); no estimate or story points filters. |
| D5 | **An empty value means "no value"**: in an exact or several-values filter, an empty value matches null (and the empty string for text). In `ExpressionHelper`, so every list has it. "Unassigned" is `assignee=none` in the address. |
| D6 | **Day ranges.** On a timestamp (Updated) the days are the person's own: the web app sends the start of the first day and the end of the last as UTC instants. A date (Due) is sent as it is. Min and max stay inclusive. |
| D7 | **`me`** stays `me` in the address, so a shared link means "assigned to whoever opens it"; the web app sends the viewer's user id. |
| D8 | **Page size** 25, 50 or 100 (`pageSize`, left out when 25). Any other value in a link is sent as it is; when the API returns fewer per page than asked, the list says "At most 100 per page." |
| D9 | **Nested properties** are shown by the Members list filtering Name and Email (contains) through `User.DisplayName` and `User.Email`, and proved by framework tests of nested filters and sorts, through a `ListFieldMap` field and through a dot path. 92D's My issues adds the Project column (`Project.Name`). |
| D10 | **Date filters use the browser's date picker** (MUI `TextField` `type="date"`, as the Due field does). Nobody types a date by hand; no new package. The app stays on MUI. |
| D11 | **Not here:** refusing filters on undeclared fields (GU-153); Link headers. |
| D12 | **Three PRs:** the framework; `ListTable` and the issue list; the other lists. |

The look is `mockups/01-issue-list-filters.svg`.

## Requirements

### Requirement 1: An empty value matches no value (framework)

1. In `filters[f]=` and in `multiValueFilters[f]` an empty value matches rows where `f` is null; for a text field, also the empty string.
2. In several values, the empty value combines with the others by OR (`multiValueFilters[assigneeId]=&multiValueFilters[assigneeId]={id}`: unassigned or that person).
3. A non-nullable field never matches an empty value (no rows for that condition, no error).
4. It works for a `ListFieldMap` field and for a dot path, on every database type `ExpressionHelper` supports.
5. Contains, starts-with, ends-with, min and max ignore an empty value, as today.

### Requirement 2: Nested properties (framework)

1. Integration tests over Postgres prove, for a nested property both as a `ListFieldMap` field (`m => m.User.Email`) and as a dot path (`User.Email`): contains, exact, several values, min and max (on a nested date or number), sort ascending and descending, and the empty value of Requirement 1.
2. The Members list's field map (`MembershipRepository`) lets Name (`displayName`) and Email (`email`) be filtered, through `User.DisplayName` and `User.Email`.

### Requirement 3: The issue list's fields (API)

1. `assigneeId` takes several values, including the empty value (Unassigned).
2. `isFlagged` takes `true` or `false`; `dueDate` and `updatedAt` take min and max; `title` takes contains; `type`, `status` and `priority` take several values.
3. The issue DTO already carries `dueDate` and `isFlagged`; nothing else changes in the API.

### Requirement 4: Column filters in `ListTable`

1. A column may declare a filter: its kind (contains, range, several values, on/off, member), the API field, the address parameter, and what the kind needs (the options and their labels, the date type, the scope whose members are offered).
2. A filterable column shows a funnel in its header: grey, or blue while the column is filtered. Clicking it opens a panel under the header; clicking outside or pressing Escape closes it; the header still sorts when clicked on its label.
3. **Several values:** a checkbox per option; applies as it is ticked.
4. **Contains:** a text box; applies as the person types, with the search box's delay, without a history entry per key.
5. **Range:** From and To, each the browser's date picker (D10); either may be empty; To is included.
6. **On/off:** Any, Yes, No (labelled for the column, for example Flagged and Not flagged).
7. **Member:** a search box and up to 20 people of the scope (as the assignee picker), plus Unassigned and Me at the top; several may be ticked.
8. Each panel has **Clear**. Any change goes back to page 1.
9. Keyboard and screen readers: the funnel is a button with a label ("Filter Status"), the panel is focusable and returns focus to the button when it closes.

### Requirement 5: Chips

1. Above the table, one chip per filtered column, in column order: the column's label and the values in words ("Status: To Do, In Progress", "Assignee: Unassigned, Me", "Due: Jan 1 – Jan 31, 2027", "Flagged: Yes"). A person's name comes from the people list; one no longer found shows "Someone removed".
2. A chip's × clears that filter; **Clear filters** clears them all (not the search or the sort). Both go back to page 1.
3. No chips row when nothing is filtered.

### Requirement 6: The page size and the cap

1. Below the table, **Rows per page** offers 25, 50 and 100; the choice is in the address (`pageSize`), left out when 25, and goes back to page 1.
2. A `pageSize` that is not one of the three is sent as it is. When the response's page size is smaller than asked, the list shows "At most 100 per page." and the selector shows the page size the API used.
3. Every list keeps its own default of 25 unless the page sets another.

### Requirement 7: The view in the address

1. Each filter is one parameter named for its column (D2): several values `a,b`; a range `from..to` (either end may be empty: `..2027-01-31`); on/off `true` or `false`; a member `none`, `me` or user ids, comma-separated; contains, the text.
2. A list's address schema is built from its columns, so a page does not write one by hand. An invalid value for a parameter is dropped and the rest of the view still opens (an old or hand-edited link never fails).
3. The address and `FilterParams` are translated in one function (D2): contains to `containsFilters`, several values and member to `multiValueFilters` (`none` as the empty value, `me` as the viewer's id), a range to `minFilters`/`maxFilters` (D6), on/off to `filters`.
4. A copied link opens the same view: filters, search, sort, page and page size. Back and forward move between views, except while typing.

### Requirement 8: The issue list (PR 2)

1. The columns Key, Type, Title, Status, Priority, Assignee, Due, Flagged, Updated; the filters of D4; the separate Status dropdown is gone.
2. Due shows the date (or nothing); Flagged shows a flag (or nothing).
3. The section beside the list (`?selectedIssue=`) keeps working with any view, and the view stays when an issue is opened or closed.

### Requirement 9: The other lists (PR 3)

1. Invitations, join links, members, member permissions (Effect) and role members: the Status dropdown becomes the Status (or Effect) column's several-values filter, with the same options.
2. The Members list filters Name and Email (contains), through the nested fields of Requirement 2.2.
3. The other filters above the table (module, group, the policy editor's) stay where they are.
4. Every list has the page size of Requirement 6 and the chips of Requirement 5.
5. Old links with `?status=1` still open, filtered on that status.

### Requirement 10: Tests and the manual guide

1. Unit tests (Vitest) for the address schema built from columns, the translation to `FilterParams` (each kind, `none`, `me`, day ranges), the chips' text, and the cap's message.
2. Integration tests for Requirements 1 to 3 (GroundUp, and Project Tracker's issue list).
3. e2e (Playwright): the issue list filtered by each kind, chips, Clear filters, a copied link, the page size and the cap; a status filter on one other list; the Members list by email.
4. TESTING.md: Part 14 walks the issue list's filters; the parts of the other lists use the column filter instead of the dropdown.

## Out of scope

Choosing or reordering columns; saved views; filters on estimate and story points; refusing undeclared filter fields (GU-153); Link headers; My issues and For you (92D).
