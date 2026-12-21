# Design: Column filters in the shared list (GU-92B)

Requirements: `requirements.md` (D1 to D12, R1 to R10). The look: `mockups/01-issue-list-filters.svg`.

## 1. The empty value (framework, R1)

`ExpressionHelper` builds every exact and several-values predicate in two places, `BuildEqualityCore` and `BuildMultiValueCore`. Both start by splitting the values:

- **Empty:** null, `""` or whitespace. ASP.NET binds `filters[f]=` and an empty `multiValueFilters[f]=` as null or `""` (depending on the binder's empty-string conversion); both count as empty, and an HTTP test proves the round trip.
- **The rest:** parsed as today. An unparseable value is still ignored.

The predicate is `(f is empty) OR (f IN rest)`:
- **f is empty:** for a nullable type `f == null`; for a string `f == null || f == ""`; for a non-nullable value type `false` (R1.3). An empty value alone on such a field gives no rows.
- Only empties: `f is empty`. Only the rest: today's predicate, unchanged.
- An exact filter (`filters[f]=`) with an empty value is the same as several values with one empty value.

Contains, starts-with, ends-with, min and max keep ignoring an empty value (R1.5). Both entry points (a dot path and a `ListFieldMap` selector) go through the two core methods, so both get it (R1.4).

**The in-memory list.** Member permissions pages its rows in memory (`EffectivePermissionRows.Page`), with `filters[effect]` and `filters[module]` only. It also reads `multiValueFilters[effect]` (by name or number, any of them), so its Effect column can take several values (R9.1). No empty value there: the effect is never empty.

## 2. Nested properties (framework, R2)

**Tests**, a new class `tests/GroundUp.Tests.Integration/Repositories/NestedListFilterTests.cs` over Postgres, on `Membership` and its `User` (a real navigation in the auth schema). Each case runs twice: through a `ListFieldMap` field (`m => m.User.Email`) and through the dot path `User.Email` (no field map):
- contains (`User.Email`), exact (`User.DisplayName`), several values (`User.Email`, with and without the empty value), min and max (`User.CreatedAt`), and sort ascending and descending (`User.DisplayName`);
- the empty value on a nullable nested field: `User.RealmName` (null for a shared-realm user), alone and with a realm name;
- the SQL is one query with a join (checked by the row count only; EF translates the navigation).

**Field maps:**
- `MembershipRepository.ListAtAsync` (the Members list at any scope) and `UserTenantRepository.ListMembersAsync` (role members): `email` and `displayName` become `SortAndFilter` (they are `Sort` today).
- `MembershipRepository.ListPeopleAtAsync` (the scope's people): adds `Filter("userId", m => m.UserId)`, so the app can ask for the names of the people a chip shows (§5). Name only stays the rule: no email filter there.

## 3. The issue list's fields (API, R3)

`IssueRepository.ListOptions`: `title` becomes `SortAndFilter` (contains); the others are declared already (`assigneeId` and `isFlagged` by `Filter`, `type`, `status`, `priority`, `dueDate`, `updatedAt` by `SortAndFilter`). `assigneeId` is `Guid?`, so the empty value means Unassigned. Nothing else changes; the DTO already has `dueDate` and `isFlagged`.

## 4. The web app's model

**A list's filters** are data, defined once in a module that both the route file and the page import (the route needs them for its address schema, the page for its columns). `src/features/list/listFilters.ts`:

```ts
type ListFilter =
  | { kind: 'values'; param: string; field: string; label: string; options: { value: string; label: string }[] }
  | { kind: 'contains'; param: string; field: string; label: string }
  | { kind: 'range'; param: string; field: string; label: string; type: 'date' | 'timestamp' }
  | { kind: 'flag'; param: string; field: string; label: string; yes: string; no: string }
  | { kind: 'member'; param: string; field: string; label: string };

type FilterValue = string[] | { from?: string; to?: string } | boolean | string;
```

- `param` is the address name (`status`, `assignee`, `due`); `field` is the API's (`status`, `assigneeId`, `dueDate`).
- `PeopleSource` gives the member panel its choices and the chips their names. It depends on the page (the project), so the page passes it to `ListTable` by the filter's `param`; the filter definitions stay static data the route can import (changed in task 3): `search(text)` (up to 20) and `byIds(ids)`. For issues, both are `GET /api/scopes/project/{id}/people` (search, and `multiValueFilters[userId]`).
- A column names its filter: `ListColumn.filter?: string` (a `param` of the list's filters).

**`ListState`** gains `pageSize?: number` and `filters: Record<string, FilterValue>`. The `status` field and `ListTable`'s `statusOptions` stay until PR 3 has moved every list; then they are removed.

**The address** (R7):
- `listSearchSchemaFor(filters)` extends `listSearchSchema` with one optional parameter per filter, and `pageSize`. Each parses its kind and drops an invalid value (`.catch(undefined)`), as the schema does today:
  - values: `a,b`, each one of the options; the router may hand a single number (`status=1`), which becomes `['1']`, so old `?status=1` links open filtered (R9.5);
  - contains: text, 1 to 200 characters;
  - range: `from..to`, `from..` or `..to`, each `yyyy-mm-dd`;
  - flag: `true` or `false`;
  - member: `none`, `me` or GUIDs, comma-separated, at most 20;
  - `pageSize`: a whole number from 1 to 1000 (a larger one is a hand-edited link: dropped).
- Routes use it: `validateSearch: listSearchSchemaFor(issueFilters).extend({ selectedIssue })`. `toListState` and `toListSearch` carry the filters through; defaults (no filter, page 1, page size 25) are left out.

**To `FilterParams`** (R7.3), one function, `filterQuery(filters, state, context)`, returning `[key, value]` pairs:

| Kind | Sent |
|---|---|
| values | `multiValueFilters[field]` once per value |
| contains | `containsFilters[field]` |
| range, date | `minFilters[field]=from`, `maxFilters[field]=to` |
| range, timestamp | the start of the local day `from` and the end of the local day `to` (`23:59:59.999`), as ISO UTC (D6) |
| flag | `filters[field]=true\|false` |
| member | `multiValueFilters[field]` per value: `none` as an empty value, `me` as `context.userId` (dropped without one) |

`listPath` adds these to the paging, sort and search it sends today, and uses `state.pageSize`. `withQuery` takes repeated values (`string[]`).

## 5. The components

- **`ColumnFilterButton`** (`src/features/list/ColumnFilter.tsx`): an `IconButton` with `FilterListIcon` next to the header's `TableSortLabel`, `aria-label` "Filter {label}", colour `action` or `primary` when active. Opens an MUI `Popover` anchored to the header cell; Escape and a click outside close it, and MUI returns the focus to the button (R4.9).
- **The panels**, one per kind, in the popover, each with **Clear**:
  - values: a `FormGroup` of `Checkbox`es;
  - contains: a `TextField`, debounced with `SEARCH_DEBOUNCE_MS` and written with `replace` (no history entry per key, R4.4);
  - range: two `TextField type="date"` (From, To), either may be empty;
  - flag: a `RadioGroup` (Any, the column's yes label, its no label);
  - member: a search `TextField`, then Unassigned and Me, then `people.search(text)` (up to 20), as checkboxes.
  Every change goes back to page 1 (R4.8).
- **`FilterChips`** (`src/features/list/FilterChips.tsx`): above the table, one MUI `Chip` per active filter in column order, `onDelete` clears it, then **Clear filters** (a text `Button`). Text from `chipText(filter, value, names)`:
  - values: the option labels, joined by ", ";
  - contains: `Title: "checkout"`;
  - range: `Due: Jan 1 – Jan 31, 2027`, `Due: from Jan 1, 2027`, `Due: until Jan 31, 2027` (`Intl.DateTimeFormat`, the person's locale);
  - flag: the yes or no label;
  - member: Unassigned, Me, and names from `people.byIds` (React Query, cached); an id with no name is "Someone removed".
- **The page size** (R6): `TablePagination` with `rowsPerPageOptions` 25, 50, 100 and `rowsPerPage` from the response's `pageSize`. When the response's page size is smaller than the one asked, an MUI `Alert` (info) above the table: "At most {n} per page." `usePageBack` uses the page size in force.

`ListTable` gets the list's `filters` and renders the buttons, the chips and the alert; a page passes `filters` and sets `filter` on its columns. Nothing else changes in the pages' code.

## 6. The issue list (PR 2, R8)

`src/features/issues/issueFilters.ts`:

| Column | Filter | Address | API field |
|---|---|---|---|
| Type | values (Task, Bug, Story, Epic) | `type` | `type` |
| Title | contains | `title` | `title` |
| Status | values (To Do, In Progress, Done) | `status` | `status` |
| Priority | values (Highest to Lowest) | `priority` | `priority` |
| Assignee | member (the project's people) | `assignee` | `assigneeId` |
| Due | range, date | `due` | `dueDate` |
| Flagged | flag (Flagged, Not flagged) | `flagged` | `isFlagged` |
| Updated | range, timestamp | `updated` | `updatedAt` |

New columns: Due (`Intl` short date, or nothing) and Flagged (`FlagIcon`, or nothing), sortable by `dueDate`. The separate Status dropdown goes. `issueListSearchSchema` becomes `listSearchSchemaFor(issueFilters).extend({ selectedIssue })`; `withListView` and `withSelectedIssue` keep the view and the open issue as today.

## 7. The other lists (PR 3, R9)

| List | Filters (address, API field) |
|---|---|
| Invitations | Status, values (`status`) |
| Join links | Status, values (`status`) |
| Members (organization and project) | Status, values (`status`); Name, contains (`name`, `displayName`); Email, contains (`email`, `email`) |
| Member permissions | Effect, values (`status` in the address, kept for old links; `effect` to the API) |
| Role members | Status, values (`status`) |

Member permissions sends `multiValueFilters[effect]` (§1); its Module filter stays above the table. The settings, definitions and policy editor filters stay where they are. `statusOptions`, `statusLabel` and `ListState.status` are then removed from `ListTable`.

## 8. Tests

- **Unit, GroundUp:** `ExpressionHelperTests` for the empty value: nullable, string, non-nullable, alone, with others, through a selector and a dot path (LINQ to objects over a list).
- **Integration, GroundUp:** `NestedListFilterTests` (§2); an HTTP test that `filters[f]=` and an empty `multiValueFilters[f]=` arrive as empty (on the Members list or the people endpoint); the people endpoint's `userId` filter; `EffectivePermissionRows` with several effects (unit).
- **Integration, Project Tracker:** `IssueListApiTests` for Unassigned, Unassigned or a person, title contains, a due range, flagged.
- **Vitest:** `listFilters.test.ts` (the schema per kind, invalid values dropped, `status=1` as `['1']`, the translation per kind, `none`, `me` with and without a user, day ranges across a time zone (a fixed `TZ` in the test), chip text, the cap message). The web app's Vitest runs without a DOM (`environment: 'node'`), so the components are proved by e2e.
- **e2e:** `issues.spec.ts`: each kind once, the chips and Clear filters, a copied link in a new page, the page size and `?pageSize=500`; PR 3: one status filter (invitations) and the Members list by email.
- **TESTING.md:** Part 14 walks the filters (14.4 rewritten); the parts that used a Status dropdown use the column filter.

## 9. The PRs

1. **Framework** (§1 to §3): the empty value, `EffectivePermissionRows`, the field maps, the issue's `title` filter, the tests. No web change.
2. **`ListTable` and the issue list** (§4 to §6): the model, the components, the issue list, Vitest, e2e, TESTING.md Part 14. The other lists keep their dropdowns, working as today.
3. **The other lists** (§7): the five lists, the Members name and email filters, the dropdown props removed, e2e and TESTING.md.

## Risks

- **The binder and empty values:** if ASP.NET drops an empty `multiValueFilters[f]=` entirely instead of binding null, §1's HTTP test fails first; the fallback is the web app sending `none` and a one-line mapping in `QueryableListExtensions` (`none` to empty) for fields that declare it. Decided in task 1 by the test, before anything depends on it.
- **Day boundaries:** `DateTime.Parse(..., RoundtripKind)` keeps the `Z` as UTC, which Npgsql needs for `timestamptz`; a test sends a range across midnight UTC.
