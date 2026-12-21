# Tasks: Column filters in the shared list (GU-92B)

Requirements and design approved (2026-12-21). One numbered task at a time, then stop for Rob's review.

**Gap analysis (applied below):**
- **`status` is two things in the address.** The base `listSearchSchema` reads `status` as one number, and the Status column filter reads `status` as a list. `listSearchSchemaFor` leaves the base `status` out when one of the list's filters uses that parameter, so the two never both parse it; old links still give `['1']`.
- **`ExpressionHelper`'s current tests** (`ExpressionHelperTests`, `ExpressionHelperSelectorTests`, `ExpressionHelperPropertyTests`, `QueryableListExtensionsTests`) assert that an unparseable value is ignored. An empty value was "unparseable" for non-strings and an exact match on `""` for strings; tests that relied on that change with task 1, each named in the commit.
- **The binder risk decides the address of Unassigned.** Task 1 starts with the HTTP test; if ASP.NET drops the empty value, the fallback (`none` mapped in `QueryableListExtensions`) is built in the same task and the design's §1 and §4 are updated before task 3.
- **Me needs the viewer's id.** The translation takes it from the session (`/auth/me`); with no session (a signed-out page never lists issues) `me` is dropped.
- **The cache key** of a list query is its `ListState`; the page size and the filters are in it, so each view is cached separately with no change.
- **Narrow screens** (fixed in #126): the chips wrap, and each header keeps its funnel next to the label; checked at 390 px in e2e.
- **TESTING.md Part 14** needs issues with a due date, a flag and no assignee: 14.4's setup creates them through the Create dialog, so the part still runs from a clean start.
- **The people endpoint's `userId` filter** returns only the scope's Active explicit members, as today; a chip for anyone else says "Someone removed", which is what R5.1 asks.

## PR 1: The framework

- [x] 1. The empty value
  - [x] 1.1 The HTTP test first: `filters[f]=` and an empty `multiValueFilters[f]=` reach `FilterParams` as empty (null or `""`); if not, build the `none` fallback and update design §1 and §4
  - [x] 1.2 `ExpressionHelper`: empty values in `BuildEqualityCore` and `BuildMultiValueCore` (nullable, string, non-nullable), alone and with others (design §1)
  - [x] 1.3 Unit tests: each case through a dot path and a selector; existing tests that assumed the old behaviour updated
  - [x] 1.4 Build; GroundUp unit and integration suites green
  - Result: ASP.NET delivers the empty values (`EmptyFilterValueHttpTests` passes over Postgres), so no `none` fallback; no existing test relied on the old behaviour.
  - **Stop: Rob reviews.**
- [x] 2. Nested properties and the field maps
  - [x] 2.1 `NestedListFilterTests` (design §2): contains, exact, several values (with the empty value on `User.RealmName`), min and max, sort both ways, through a field map and a dot path
  - [x] 2.2 `MembershipRepository.ListAtAsync` and `UserTenantRepository.ListMembersAsync`: `email` and `displayName` filterable; `ListPeopleAtAsync`: `userId` filterable; tests over HTTP (Members by email, people by ids)
  - [x] 2.3 `EffectivePermissionRows`: `multiValueFilters[effect]`; unit tests
  - [x] 2.4 `IssueRepository`: `title` filterable; Project Tracker `IssueListApiTests`: Unassigned, Unassigned or a person, title contains, a due range, an updated range across midnight UTC, flagged
  - [x] 2.5 ARCHITECTURE.md: the empty value and nested filters, where `FilterParams` is described
  - [x] 2.6 All suites green
  - **Stop: Rob reviews PR 1. Open the PR.**

## PR 2: `ListTable` and the issue list

- [x] 3. The model
  - [x] 3.1 `listFilters.ts`: the `ListFilter` kinds, `listSearchSchemaFor`, `filterQuery`, `chipText` (design §4, §5); `withQuery` with repeated values; `ListState.filters` and `pageSize`; `listPath` sends them
  - [x] 3.2 Vitest: the schema per kind (invalid values dropped, `status=1` as `['1']`, the base `status` left out), the translation per kind (`none`, `me` with and without a user, day ranges in a fixed time zone), chip text, the cap message
  - [x] 3.3 `tsc`, ESLint, Vitest green; the 14 lists unchanged on screen
  - **Stop: Rob reviews.**
- [x] 4. The components and the issue list
  - [x] 4.1 `ColumnFilterButton` and the five panels, `FilterChips`, the page size and the cap alert in `ListTable` (design §5)
  - [x] 4.2 The issue list: `issueFilters.ts`, the Due and Flagged columns, the Status dropdown removed, `issueListSearchSchema` from the filters (design §6)
  - [x] 4.3 e2e `issues.spec.ts`: each kind once, the chips and Clear filters, a copied link in a new page, the page size, `?pageSize=500`, 390 px wide
  - [x] 4.4 TESTING.md Part 14: 14.4 uses the Status column filter; a new 14.9 walks every kind, chips, a copied link and the page size (its first step makes the due date and the flag it needs)
  - [x] 4.5 All suites green; push
  - Found on screen: the funnels wrapped under the titles; each header now keeps its title, funnel and help on one line, and `ListTable`'s cells are 8px instead of MUI's 16px at the sides, so nine columns fit a laptop (every list gets the same).
  - **Stop: Rob reviews PR 2. Open the PR.**

## PR 3: The other lists

- [x] 5. Every list on the column filters
  - [x] 5.1 Invitations, join links, members (organization and project), member permissions (Effect), role members: the Status dropdown becomes the column filter (design §7); old `?status=1` links work
  - [x] 5.2 The Members list: Name and Email (contains), through the nested fields
  - [x] 5.3 `statusOptions`, `statusLabel` and `ListState.status` removed from `ListTable`
  - [x] 5.4 e2e: the invitations status filter, the Members list by email; the e2e that used a Status dropdown updated
  - [x] 5.5 TESTING.md: the parts that used a Status dropdown use the column filter; a Members step by email
  - [x] 5.6 BUILD_PHASES.md: 92B done; tick this list
  - [x] 5.7 All suites green; push
  - **Stop: Rob reviews PR 3. Open the PR.**
- [x] 6. After the merge: switch to main and pull; GU-92 comment (92B done, 92D next); GU-92 stays In Progress for 92D
