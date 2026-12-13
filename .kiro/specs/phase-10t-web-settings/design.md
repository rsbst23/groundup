# Design: Settings Pages (GU-91)

Requirements: [requirements.md](requirements.md). Builds on GU-105 (scopes) and GU-112 (the request's scope).

## 1. Overview

| PR | Requirements | What |
|---|---|---|
| 91a | 1 | The "-below" permissions; one authorizer for read, write and delete over the scope chain; reads checked in the service |
| 91b | 2, 3, 4 | One-query resolution; the chain and children endpoints; the write checks, empty deletes, event masking, paged lists, `CustomValidatorType` removed |
| 91c | 5 | `/s/{scope}/settings` and `/s/{scope}/settings/{key}` with the tree |
| 91d | 6 | `/s/{scope}/settings/admin` (groups, definitions; levels read-only) |

Layers stay as they are: the settings service (`GroundUp.Services`) knows scopes through Core abstractions (`ICurrentScope`, `IScopeChainService`, `IScopeHierarchy`, `IScopeLevelRegistry`); who may do what comes from `ISettingsAuthorizer`, which the auth module implements and which allows everything without it.

## 2. Permissions and authorization (91a)

### 2.1 Keys

`PermissionKeysAuth` adds, module `settings`:

| Key | Name | Description |
|---|---|---|
| `settings.read-below` | Read settings below | Read settings in every scope below this one, and see those scopes in the settings tree |
| `settings.manage-below` | Manage settings below | Change settings in every scope below this one |

The catalogue sync adds them; the built-in Admin roles are allowed every key, so they hold them with no seeding. `settings.manage` implies `settings.read`, and `settings.manage-below` implies `settings.read-below` (the authorizer checks both keys; roles need not hold both).

### 2.2 `ISettingsAuthorizer`

Today: `AuthorizeWriteAsync` and `AuthorizeDeleteAsync(key, levelId, levelKey, scopeId)`. Added, all taking a `ScopeRef`:

```csharp
Task<bool> CanReadAsync(ScopeRef scope, CancellationToken ct = default);
Task<bool> CanManageAsync(ScopeRef scope, CancellationToken ct = default);   // no logging: for canEdit flags
Task<bool> SeesAllChildrenAsync(ScopeRef parent, CancellationToken ct = default); // D3
```

`AllowAllSettingsAuthorizer` returns true for each. The write and delete methods keep their signatures and use `CanManageAsync` plus the subtree rule (2.4), logging refusals as today.

### 2.3 The rule (auth module, `SettingsAuthorizer`)

For a scope S, with S's chain from `IScopeChainService` (S first, then its ancestors to System):

1. No user: refused (`Unauthenticated` for writes).
2. System Admin: allowed.
3. At S: the decision for `settings.manage` (or `settings.read` / `settings.manage` for reads) at S, as `HasPermissionAtScopeAsync` computes it (roles held at S and the roles S inherits). **Denied** refuses at once, even with a "-below" key above (requirement 1.3). **Allowed** allows.
4. Otherwise, for each ancestor A of S, nearest first: `settings.manage-below` (reads: `settings.read-below` or `settings.manage-below`) **allowed** at A allows; a **Deny** of that key at A refuses.
5. Otherwise refused.

Step 3 needs "denied" apart from "not granted": `IPermissionService` gets `GetDecisionAtScopeAsync(userId, key, scope)` returning `EffectiveDecision` (Allowed, Denied, NotGranted), computed from the same cached data as `HasPermissionAtScopeAsync` (which becomes `== Allowed`). Cost: at most one cached decision per chain node and key; chains are a handful of scopes.

`SeesAllChildrenAsync(P)`: System Admin, or `settings.read-below`/`settings.manage-below` allowed at P or above, or `auth.scopes.manage-below` at P or above (the scope picker's rule).

`ISettingScopeOwnerResolver` is deleted, with the "current tenant only" check; the owning tenant is no longer needed (the chain answers who holds what).

### 2.4 Read-only above (D1)

A write or delete at S also needs the request's scope (`ICurrentScope`) to be S or one of S's ancestors. A scope above the request's scope is `403` for everyone, System Admins included: to change it, open that scope (its tab). The setup exception (System, allowlisted key, setup not complete) is checked first and unchanged. SDK callers without a request register `FixedCurrentScope` with the scope they work in (System for a job that may change anything), and write at or below it.

### 2.5 Reads checked in the service

`[RequiresPermission("settings.read")]` checks the key at the request's scope only, so a "-below" key held above would not count. The attribute is removed from the `ISettingsService` read methods (`GetAllForScopeAsync`, `GetGroupAsync`, `GetTypedValueAsync`), which call `CanReadAsync(request scope)` and return `403` with `PERMISSION_REQUIRED` naming `settings.read` (the GU-98 refusal shape). `GetAsync<T>` stays unchecked: it is the API for application code reading its own configuration, and the HTTP layer never calls it directly. `SettingsAuthorizationStartupValidator` keeps checking `ISettingsAdminService` (still attribute-based); it skips `ISettingsService` once no method has an attribute.

## 3. Resolution with one values query (91b)

Repository (`ISettingsRepository`), replacing `GetValueAsync` loops and the unfiltered `GetValuesForDefinitionsAsync`:

```csharp
Task<IReadOnlyList<SettingValueDto>> GetValuesAsync(
    IReadOnlyCollection<Guid> definitionIds, IReadOnlyCollection<SettingScopeEntry> entries, CancellationToken ct = default);
```

One query: `WHERE SettingDefinitionId IN (...) AND ScopeId IN (entry scope ids)`, `AsNoTracking`; the exact `(LevelId, ScopeId)` pairs are matched in memory (scope ids are GUIDs, so the IN list already narrows to the chain). `GetAsync<T>` reads the definition and then this; the list reads read a page of definitions (section 6) and then this. The most specific entry with a row wins; definitions' allowed levels still filter entries.

## 4. A key's values along the chain and below (91b)

### 4.1 DTOs (Core)

```csharp
public sealed record SettingNodeDto(
    Guid LevelId, string LevelKey, Guid ScopeId, string Name,   // LevelId for PUT
    bool HasValue, string? Value, Guid? ValueId,      // Value null when secret or not readable
    string? EffectiveValue, string? SourceLevelKey, Guid? SourceScopeId,
    bool CanRead, bool CanEdit, bool LevelAllowed, bool CanHaveChildren);

public sealed record SettingChainDto(SettingDefinitionDto Definition, IReadOnlyList<SettingNodeDto> Chain); // System first
```

`CanHaveChildren` comes from the levels (a level with child levels, or one that nests); the client finds an empty branch when it opens it, as the scope picker does. This replaces requirement 3.2's "whether it has children", which would cost one children query per child.

### 4.2 `GET /api/settings/{key}/values`

1. Request scope R, its chain (`IScopeChainService`), the definition.
2. `CanReadAsync(R)` or `403`.
3. One values query (section 3) for the chain's entries.
4. For each node, System first: its own value (decrypted and with secret references handled as the list reads do), the effective value from the nearest node at or above it with a value, `CanRead` and `CanEdit` (`CanManageAsync` and the subtree rule: only R and nothing above can be editable here, so entries above R are `CanEdit = false` without a check). `CanEdit` is also false for a read-only setting and a level the key does not allow (`LevelAllowed = false`). Values the caller may not read, and secrets, are left out (`HasValue` stays). A key with `IsVisible = false` is still answered (lists hide it, reads by key do not).

### 4.3 `GET /api/settings/{key}/values/children?parentLevel=&parentScopeId=&level=`

`FilterParams`: paging, `SearchTerm` (name), filter `overridesOnly=true`.

1. The parent P must be R or below R (its chain contains R), else `404`; System Admins may name any node. `CanReadAsync(P)` or `403`.
2. P's chain and effective value: one values query.
3. The page of children at `level`:
   - `SeesAllChildrenAsync(P)`: `IScopeHierarchy(level).GetChildrenAsync(P, filter)` (paged and searched by the hierarchy).
   - otherwise only the caller's memberships among P's children, through `ISettingsScopeBrowser` (below).
   - `overridesOnly`: the scope ids at `level` with a row for the key (one query, `ScopeId` only), then `GetNodesAsync(ids)`, kept when their parent is P and the name matches, sorted by name and paged in memory. The id list is bounded by the key's rows at that level.
4. One values query for the page's children (own values); effective = own value, else P's effective value.
5. `CanEdit`: when `CanManageAsync(P)` is allowed through a "-below" key held at P or above, every child is editable (one check); otherwise one cached decision per child.

`ISettingsScopeBrowser` (Core abstraction): `ListMemberChildrenAsync(parent, levelKey, filter)`. Default (no auth module): the hierarchy's children. The auth module's implementation uses the scope directory's member-children query (GU-105), the one the scope picker uses.

### 4.4 Cost

Chain endpoint: the definition, the chain (cached), one values query, a cached decision per node. Children page: the parent's chain and values (one query), the hierarchy page, one values query, the decisions. Query-count tests cover a depth-5 chain and a children page under a tenant with about 10,000 workspaces.

## 5. Write checks and fixes (91b)

| Check | Where | Answer |
|---|---|---|
| Empty or whitespace value | `SetAsync` | Deletes the row at (level, scope) if any, publishes `SettingChangedEvent` (`NewValue` null); `200` with no data ("cleared"). A required setting at System is `400` (nothing above it to inherit) |
| Data type | `SettingValueValidator` (new, Services) using `SettingValueConverter`'s parsing | Bool `true`/`false`; Int/Long/Decimal invariant culture; Date `yyyy-MM-dd`; DateTime ISO 8601; Json parses; `400` "'{name}' must be a {type}" |
| Options | same | Each value must be an option's value |
| AllowMultiple | same | A JSON array of strings (of options when there are options) |
| Scope fits level | `SetAsync` (a delete by id may remove a value whose scope is gone) | System: scope must be `ScopeIds.System`; other levels: `IScopeChainService.GetChainAsync` finds the scope at that level; else `400` (with the auth module the authorizer, which needs the chain too, answers `403` first) |
| Event masking | `SetAsync`, `DeleteValueAsync` | For `IsSecret`, `OldValue` and `NewValue` are the mask (`***REDACTED***`) |
| `IsVisible = false` | list reads | Left out; `GetAsync<T>` and `GetTypedValueAsync` by key unchanged |
| `CustomValidatorType` | entity, DTOs, configuration, mapper | Removed; the sample adds a migration dropping the column (an application owns its settings migrations and does the same) |
| A deleted scope's values | `ISettingsService.DeleteValuesForScopeAsync(ScopeRef)` (new; one `ExecuteDelete`, then a `SettingChangedEvent` per removed key for the cache) | Called by the application when it deletes a scope of its own level, next to `IScopeLifecycleService.OnScopeDeletedAsync`; the sample's `WorkspaceService` does. No permission check: the caller has already been allowed to delete the scope |

## 6. Paged lists (91b, D9)

`ListFieldMap`s (GU-98) on `SettingDefinition`:

| List | Sort | Filter | Search |
|---|---|---|---|
| `GET /api/settings` (resolved) | `key`, `name`, `group`, `displayOrder` (default) | `group` (group key) | key, name |
| `GET /api/settings/definitions` | same, plus `dataType` | `group`, `dataType` | key, name |
| `GET /api/settings/groups` | `key`, `name`, `displayOrder` (default) | none | key, name |

Definitions are paged in the database, then the page's values are read with one query (section 3). `ResolvedSettingDto` gains `SourceLevelKey` and `SourceName`, taken from the chain (no extra query), so the list can say where a value comes from. `GET /api/settings/groups/{groupKey}` stays (a group is small) but goes through the same code with the group filter. `GET /api/settings/levels` returns the scope levels, unchanged.

## 7. HTTP summary

| Method and path | Who | Notes |
|---|---|---|
| `GET /api/settings?…` | read at R | paged, resolved for R |
| `GET /api/settings/{key}` | read at R | effective value for R (masked secret) |
| `GET /api/settings/{key}/values` | read at R | section 4.2 |
| `GET /api/settings/{key}/values/children?…` | read at the parent | section 4.3 |
| `PUT /api/settings/{key}` | manage at the target, at or below R | body `{ value, levelId, scopeId }`; empty value deletes |
| `DELETE /api/settings/values/{id}` | manage at the row's scope, at or below R | unchanged otherwise |
| `GET/POST/PUT/DELETE /api/settings/definitions`, `/groups` (sample) | System Admin to change; `settings.read` to list | paged lists |

## 8. Web app (91c)

### 8.1 Routes and links

- `routes/s.$scope/settings.index.tsx` (replaces the placeholder) and `routes/s.$scope/settings.$key.tsx`; both keep their view in the URL (GU-98 search schemas).
- `samePageIn` (GU-112): `settings/{key}` keeps the key (a key is the same in every scope); `settings/admin` stays too. Other detail pages still go to their list.
- `api/settings.ts`: `listSettings(filter)`, `getSettingChain(key)`, `listSettingChildren(key, parent, level, filter)`, `setSetting(key, { value, levelId, scopeId })`, `deleteSettingValue(id)`. Query keys start with `['settings']`; a write invalidates `['settings']`.

### 8.2 The list page

`ListTable` (GU-98): Name (and key), Effective value, From (the source scope's name and level), Group; group filter, search, sort, paging. A row opens the key's page.

### 8.3 The key's page

- Header: name, key, type and rules, allowed levels, description.
- **Above** (read-only): the chain from System to R's parent, each a row with its own value or "—", linking to that scope's page for this key (`/s/{levelKey}:{scopeId}/settings/{key}`, a real link: Ctrl-click opens a new tab).
- **Here and below**: R's row with the editor, then its children per child level, loaded a page at a time (**Show more**), with a search box when a level has more than one page; each child row expands the same way. **Only show overrides** applies to every open level.
- A row: name and level, its own value or "Inherits", the effective value and where it comes from, and **Save** / **Clear** when `canEdit`. A level the key does not allow shows "Not set at this level". A value the caller may not read shows "Set" or "Not set".
- Editors by data type (D10), in `features/settings/valueEditor.tsx`, with pure conversion helpers (`toEditorValue`, `fromEditorValue`) unit-tested per type.
- Mockups before code (D13): the key's page (above, here, below, a secret, a multi-select) and the list.

### 8.4 Demo settings (sample, Development)

`DevSettingsSeeder` adds a `demo` group, allowed at System, Tenant and Workspace: `demo.text` (String, max 50), `demo.count` (Int, 0 to 100), `demo.big-number` (Long), `demo.ratio` (Decimal), `demo.enabled` (Bool), `demo.start-date` (Date), `demo.reminder-at` (DateTime), `demo.layout` (Json), `demo.color` (options red/green/blue), `demo.channels` (multiple options email/sms/push), `demo.api-key` (secret), `demo.locked` (read-only, with a System default). Idempotent (`EnsureDefinitionAsync`).

## 9. Admin pages (91d)

`/s/{scope}/settings/admin` (a **Settings admin** item in the navigation for System Admins): tabs **Definitions**, **Groups** (paged, sortable, searchable tables; create, edit, delete) and **Levels** (read-only, the scope levels). Visible in the navigation for System Admins; others get the page's "System Admin required" message (`ROLE_REQUIRED` from the API). The definition form follows requirement 6.2; options are edited in a small table; allowed levels are checkboxes from the scope levels.

## 10. Tests

- **Unit (91a)**: the rule of 2.3 with a substitute `IPermissionService`: allowed at S; inherited at a child tenant; "-below" at the parent, grandparent; Deny at S beats "-below" above; Deny of the "-below" key; read implied by manage; System Admin; no user; read-only above (2.4); setup exception; `SeesAllChildrenAsync`.
- **Unit (91b)**: one-query resolution picks the most specific; the validator per data type, options, multiple; empty deletes; scope fits level; masking in events; `IsVisible` in lists.
- **Integration (sample host)**: an organization's Tenant Admin edits a workspace's value; a member with `settings.manage` at the workspace only; a role at the tenant with `settings.manage-below`, and with it denied at one workspace; a child tenant through inheritance; a write above the request's scope refused; the chain endpoint (masking, unreadable entries); the children endpoint (`overridesOnly`, `settings.read-below` showing non-member children, members only otherwise, `404` outside the subtree); two scopes with one token reading different effective values; paged lists; the `CustomValidatorType` migration.
- **Query counts**: a single key at depth 5; a list page; a children page with about 10,000 workspaces.
- **Web**: API functions, editor conversions, tree state (open levels, pages, overrides), URL state, `samePageIn` for settings.
- **Playwright**: TESTING.md Part 9 (Alice sets a value at her organization, overrides it in a workspace, a second tab shows each scope's effective value; Bob with `settings.read-below` sees but cannot change; Sam at System).

## 11. Docs

ARCHITECTURE.md settings section (the rule of 2.3, read-only above, the "-below" keys, the endpoints and their cost); the API guide's Part 11 and 14.4; TESTING.md Part 9; BUILD_PHASES.md.

## 12. Notes for review

- **Read-only above applies to System Admins too** (2.4); requirement 1.5 ("everything, at any scope") is read as "from that scope's tab".
- **`GetDecisionAtScopeAsync`** is a new `IPermissionService` method (2.3), needed to let a Deny at S beat a "-below" key above.
- **`CanHaveChildren`** replaces "has children" (4.1), to keep a children page at a fixed number of queries.
- **Reads move from the attribute to the service** (2.5); `GetAsync<T>` stays unchecked for application code.
