# Requirements: Settings Pages (GU-91)

## Context

GU-91 adds the test console's settings pages, and the backend work they need. It builds on GU-105 (scopes: levels, chains, roles given at scopes, the entry rule) and GU-112 (each request names its scope; each browser tab works in its own). This replaces the draft of 28 November, written before both.

What exists (checked against main after GU-112):
- **Scopes and chain.** `IScopeLevelRegistry`, `IScopeHierarchy` and `IScopeChainService` give the levels, a scope's parent and children, and its chain to System with the owning tenant. The sample has a Workspace level. `DefaultScopeChainProvider` turns the request's scope (`ICurrentScope`) into the settings chain: workspace → tenant → parent tenants → System. Children of a scope are listed by `GET /api/scopes/{levelKey}/{scopeId}/children` (paged, searchable) for members, or everyone for a holder of `auth.scopes.manage-below` above.
- **Storage.** `SettingValue (SettingDefinitionId, LevelId, ScopeId)`, unique; System has its own scope id (`ScopeIds.System`), so there is one System row per key.
- **Resolution.** `GetAsync<T>` reads one value per chain entry until it finds one (a query each). The list reads (`GetAllForScopeAsync`, `GetGroupAsync`) load every value of every definition for every scope (`GetValuesForDefinitionsAsync` has no scope filter) and filter in memory.
- **Writes.** `SetAsync` checks authorization, read-only, allowed levels, required, min/max, length, regex and `ISettingWriteValidator`s. It does not check the data type, `Options` or `AllowMultiple`, nor that the scope belongs to the level. An empty value is stored as a null row, which hides the parent's value in `GetAsync` but not in the list reads.
- **Authorization.** `SettingsAuthorizer`: the setup allowlist, signed in, System Admin, then `settings.manage` only when the scope's owning tenant is the **current** tenant (`ISettingScopeOwnerResolver` for levels below Tenant, which nothing implements). Permissions in the catalogue: `settings.read`, `settings.manage`.
- **Events.** `SettingChangedEvent` carries `OldValue` and `NewValue` in plain text, secrets included.
- **HTTP.** `SettingsController`: `GET /api/settings` (all resolved, not paged), `GET /api/settings/{key}`, `GET /api/settings/groups/{groupKey}`, `PUT /api/settings/{key}`, `DELETE /api/settings/values/{id}`. The admin controllers (groups, definitions) are in the sample and return full lists. Nothing lists a key's values along the chain or below.
- **Definitions.** `IsVisible`, `DependsOnKey/Operator/Value` and `CustomValidatorType` exist; nothing uses them.
- **Web.** `/s/{scope}/settings` is a placeholder.

## Decisions (with Rob)

| # | Decision |
|---|---|
| D1 | One reusable settings tree, rooted at the **tab's scope** (GU-112). The chain **above** it is shown **read-only** (to change a value there, open that scope in a tab); the scope **and everything below** is editable where permitted; siblings and other subtrees are not shown. A System tab roots at System. |
| D2 | **Granular permissions**: `settings.read` and `settings.manage` at a scope; **`settings.read-below`** and **`settings.manage-below`** held at a scope count in every scope below it. Separate from `auth.scopes.manage-below`. Roles that count below through the level's role inheritance (a child tenant) keep doing so. |
| D3 | `settings.read-below` also lets the settings tree **show the child scopes** under a scope, even ones the caller cannot enter or is not a member of. Only in the settings tree; the scope picker is unchanged. |
| D4 | No "N below" badges; an **Only show overrides** filter per level instead. |
| D5 | Empty value = **delete the row**, so the scope inherits again. |
| D6 | The server validates **data type, Options and AllowMultiple** (a JSON array) on write; lists leave out `IsVisible = false`; `DependsOn*` is for the UI only; `CustomValidatorType` is removed in favour of `ISettingWriteValidator`. |
| D7 | A **scope that does not belong to its level** is refused. |
| D8 | **Secrets masked** in `SettingChangedEvent`. |
| D9 | Lists (`/api/settings`, definitions, groups) take **`FilterParams`** and are paged. |
| D10 | Input controls by data type: Bool switch; Int/Long/Decimal number with min and max; String text with length and regex; Options select (multi-select with AllowMultiple); Date and DateTime pickers; Json textarea with a parse check; secrets write-only; read-only settings display only. |
| D11 | Refusals go through ErrorPanel, naming what is missing; no new error codes unless listed here. |
| D12 | **Performance**: one query reads a key's values for a whole chain; a page of children reads their values with one query; query-count tests at depth 5 with about 10,000 workspaces. |
| D13 | PRs: **91a** authorization and the "-below" permissions; **91b** backend fixes and the new read endpoints; **91c** the settings page; **91d** the admin pages. Mockups first for the pages. |

## Requirements

### Requirement 1: Permissions and authorization (91a)

1. The permission catalogue adds `settings.read-below` ("Read settings below") and `settings.manage-below` ("Manage settings below"), module `settings`. The built-in Admin roles, which are allowed every permission, include them (so an organization's Tenant Admin can manage its workspaces' settings).
2. **Read** at scope S is allowed when the caller holds `settings.read` at S (directly, or through role inheritance), or `settings.read-below` at any scope above S. `settings.manage` and `settings.manage-below` imply the matching read.
3. **Write or delete** at scope S is allowed when the caller holds `settings.manage` at S, or `settings.manage-below` at any scope above S; and S is the request's scope or below it (D1: read-only above). A Deny (GU-103) on the key at S or on the "-below" key where it is held refuses.
4. System level: a System Admin, as today; and the setup allowlist exception stays (allowlisted key, System, setup not complete, no user needed).
5. A System Admin may read and change everything, at any scope.
6. The owning tenant comes from the scope's chain; `ISettingScopeOwnerResolver` and the "current tenant only" rule are removed.
7. Refusals: `401` without a user, `403 FORBIDDEN` (with the missing permission named, as GU-98 refusals do); nothing is written and no event is published.
8. The rules live in `SettingsAuthorizer` (auth module). Without the auth module, `AllowAllSettingsAuthorizer` stays.

### Requirement 2: Resolution with one values query (91b)

1. `GetAsync<T>` reads the key's values for every chain entry in **one query** and picks the most specific.
2. The list reads read only the values of the chain's `(level, scope)` pairs.
3. Caching, decryption, secret references and masking keep working; the cache key still includes the chain.
4. Query-count tests (D12): a single key at depth 5 is a fixed number of queries; a list page too.

### Requirement 3: A key's values along the chain and below (91b)

1. `GET /api/settings/{key}/values` returns the key's definition and the **chain** from System down to the request's scope: each entry with its level (id and key), scope id, display name, the value set there (decrypted as the list reads do; masked when secret) and its value id, whether it is the effective source, and `canEdit` (false for a read-only setting or a level the key does not allow). Entries the caller may not read show that a value is set or not, without the value. A key hidden from lists (`IsVisible = false`) can still be read by key.
2. `GET /api/settings/{key}/values/children?levelKey=&scopeId=` returns a **page** of the children of a node at or below the request's scope (`FilterParams`: search by name, paging; `overridesOnly=true` keeps children with their own value). Each child has its own value or none, its effective value and source, `canEdit`, and whether it has children. One values query per page.
3. Children are listed when the caller may read settings at the parent or below (`settings.read-below` at the parent or above, D3), or is a member of them; otherwise only their memberships, as the scope picker does.
4. A node outside the request's scope's subtree is `404` (System Admins may ask for any node).
5. Both need read permission at the request's scope (Requirement 1.2).

### Requirement 4: Backend fixes (91b)

1. **Empty value deletes** (D5): `PUT` with an empty or whitespace value deletes the row at that level and scope (nothing when there is none) and publishes the change. Both read paths treat "no row" alike.
2. **Type checks** (D6): the value must parse as the definition's data type (invariant culture; Bool `true`/`false`; Date `yyyy-MM-dd`; DateTime ISO 8601; Json parses). With `Options`, each value is an option. With `AllowMultiple`, the value is a JSON array (of options when there are options). `400` naming the setting.
3. **Visibility** (D6): list reads leave out `IsVisible = false`; a single read by key still works.
4. **CustomValidatorType** (D6): the property and its column are removed (migration).
5. **Scope fits level** (D7): System with another scope id, or a scope the level's hierarchy does not know, is `400`.
6. **Event masking** (D8): `SettingChangedEvent` for a secret carries the mask instead of `OldValue` and `NewValue`.
7. **Paged lists** (D9): `GET /api/settings`, the sample's definitions and groups lists take `FilterParams` and return `PaginatedData` with the paging headers; field maps in the design. `/api/settings` filters by group, and each row names where its value comes from (the source scope's level key and name).
8. **A deleted scope leaves no values**: the settings service removes a scope's values (`DeleteValuesForScopeAsync`), and the sample calls it when it deletes a workspace, as it calls the auth module's `OnScopeDeletedAsync`. Applications that delete scopes of their own levels do the same (documented).

### Requirement 5: Settings page (91c)

1. **`/s/{scope}/settings`**: a table of the visible settings resolved for the tab's scope: name and key, effective value (masked for secrets), where it comes from, group; group filter, search, sorting, paging; the view in the URL (GU-98).
2. **`/s/{scope}/settings/{key}`**: the definition (type, rules, allowed levels, description) and the **tree** (D1):
   - the chain above the tab's scope, read-only, each entry linking to that scope's settings page for the key (Ctrl-click for a new tab);
   - the tab's scope and its subtree, children loaded and paged per node;
   - each node: its own value or "inherits", the effective value and its source, **Save** and **Clear** when `canEdit`;
   - **Only show overrides** (D4).
3. Input controls follow D10. A secret shows "set" or "not set" and takes a new value only. A read-only setting shows its value without controls.
4. Without read permission the pages say which permission is missing.
5. Moving the tab to another scope (picker, top bar) keeps the key's page (the "same page" rule of GU-112 covers `settings/{key}`).
6. **Demo settings** (sample, Development only): a `demo` group with one setting per data type, one with options, one with multiple options, a secret and a read-only one, allowed at System, Tenant and Workspace, so every editor and the tree can be tried without SQL.

### Requirement 6: Admin pages (91d)

1. **`/s/{scope}/settings/admin`** (System Admins, who also get it in the navigation; others see the missing role): tabs for **groups** and **definitions**, each a paged, sortable, searchable table with create, edit and delete. Levels are the scope levels (GU-105), shown read-only.
2. The definition form: basics (key, name, description, group, category, data type, default), validation (required, min/max, length, regex, message), options (value, label, order; allow multiple), allowed levels, visibility and read-only, dependency (`DependsOnKey/Operator/Value`).
3. Refusals (`ROLE_REQUIRED`, `409` in use, `400` validation) through ErrorPanel.

### Requirement 7: Tests and docs

1. Unit tests: the authorization rules (at the scope, "-below" above, role inheritance, read-only above, Deny, System Admin, setup exception); one-query resolution; type, options and multiple validation; empty deletes; scope fits level; event masking.
2. Integration tests (sample host): writes and reads across the hierarchy (an organization's admin in a workspace with and without `settings.manage-below`; a child tenant through inheritance; a Deny; a scope above refused); the chain and children endpoints (`overridesOnly`, children shown with `settings.read-below`, 404 outside the subtree); two tabs (two scopes, one token) reading different effective values; paged lists; the `CustomValidatorType` migration.
3. Query counts (D12): single key at depth 5; a list page; a children page with about 10,000 workspaces.
4. Web tests: API functions, input-control conversion per data type, tree state, URL state. Playwright: TESTING.md Part 9 scripted.
5. Docs: ARCHITECTURE.md (settings authorization, the "-below" permissions, chain and cost, removing a deleted scope's values, the `CustomValidatorType` column an application's migration drops), the API guide (its Part 11 and 14.4), TESTING.md **Part 9**, BUILD_PHASES.md.
