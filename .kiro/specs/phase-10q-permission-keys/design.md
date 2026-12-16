# Design: Consistent Permission Keys and Related Permissions (GU-118, GU-110)

Requirements: `requirements.md` (approved). This document says where each part lives and how it works.

## 1. Overview

```
GroundUp.Auth.Core
  PermissionAccessLevel, PermissionDefinition, PermissionConvention      (new: the vocabulary and the rules)
  IPermissionDefinitionProvider                                           (new: how a module or app contributes)
  AuthPermissionDefinitions, SettingsPermissionDefinitions               (new: the 30 keys, with their texts)
  PermissionKeysAuth                                                      (constants only; All and RenamedKeys go)
GroundUp.Auth.Services
  PermissionCatalogValidator + startup check                              (new)
  SettingsAuthorizer, service interfaces' [RequiresPermission]            (new keys, nothing implied)
  AddPermissionDefinitions<T>()                                           (new: the app's registration)
GroundUp.Auth.Data.Postgres
  Permission rows get Resource, AccessLevel, Requires; one migration      (changed)
  DefaultPermissionSeeder reads the providers, updates text, warns on stale rows
GroundUp.Auth.Api / Repositories
  Catalogue: resource, accessLevel, requires; filters; GET /api/permissions/resources
Project Tracker web
  keys, shell links, button checks; policy editor: filters, roll-ups, warnings
```

Dependencies keep the layer rules: `Core` knows nothing of other projects; the seeder (Data.Postgres) and the validator (Services) read `IPermissionDefinitionProvider` from Core.

## 2. The vocabulary (Auth.Core)

```csharp
public enum PermissionAccessLevel { Read = 0, Write = 1, PermissionsManagement = 2 }

public sealed record PermissionDefinition(
    string Key, string Name, string Description, string TranslatorNote,
    PermissionAccessLevel AccessLevel,
    IReadOnlyList<string> Requires,      // empty when none
    bool SystemOnly = false)
{
    public string Module => ...;         // first segment: "auth", "settings"
    public string Resource => ...;       // middle segment ("members"), or the module name for a two-part key
    public string Operation => ...;      // last segment
}
```

`Module`, `Resource` and `Operation` are read from the key, never written twice. The text lives in the definition; there is no second list.

### The convention (`PermissionConvention`)

One static class holds the rules; CLAUDE.md quotes it, the tests and the startup check call it.

- **Shape:** `^[a-z][a-z0-9]*(\.[a-z][a-z0-9]*(-[a-z0-9]+)*){1,2}$`, that is two or three segments; hyphens only inside a resource segment (`role-policies`).
- **Operations:** `Standard = { read, create, update, delete }`. `ExtraVerbs` is a dictionary verb to reason: `assign` (give a role to someone), `delegate` (use a management right in the scopes below), `revoke` (withdraw an invitation or a link, keeping its record). A new verb is one line here.
- **Levels:** `read` must be Read; `create`, `update`, `delete`, `revoke` must be Write or PermissionsManagement; `assign` and `delegate` must be PermissionsManagement. Resources whose changes alter who may do what (`policies`, `role-policies`) are PermissionsManagement for every operation except `read`.
- **`Validate(definition)`** returns a list of problems in words; `ValidateAll(definitions)` adds the cross rules: no duplicate key, every `requires` names a registered key, none names itself, no cycle (depth-first with the path in the message), descriptions and notes present and long enough (R4.4).

`CreatePermissionDtoValidator`'s own regex (no hyphen) is replaced by `PermissionConvention.IsValidKey`, so there is one rule.

## 3. Contributing definitions

```csharp
public interface IPermissionDefinitionProvider
{
    IReadOnlyList<PermissionDefinition> GetDefinitions();
}
```

- `AuthPermissionDefinitions` (the 23 `auth.*` keys) and `SettingsPermissionDefinitions` (the 6 `settings.*` keys) are `sealed` providers in Auth.Core. The settings keys sit in the auth module only because the settings authorizer does; when it moves, the provider moves with it.
- `AddGroundUpAuth()` registers both as singletons. An application registers its own with `services.AddPermissionDefinitions<MyPermissions>()` (an extension in `GroundUp.Auth.Services`: `TryAddEnumerable` of the provider). No module registers another module's provider.
- `PermissionCatalog` (a plain class in **Auth.Core**, registered as a singleton) merges every provider's list once. It exposes `All`, `Find(key)` and the validation result. It lives in Core because the seeder is in Data.Postgres, which the layer rules (`LayerRulesTests`) do not let depend on Services; the startup validator (Services) and the seeder both use it.
- **Settings key strings** are written in three places today (`PermissionKeysAuth`, and private constants in `SettingsService` and `SettingsTreeService`, which cannot reference Auth). One source: `SettingsPermissionKeys` in `GroundUp.Core` (`Read`, `Update`, `Delete`, `BelowRead`, `BelowUpdate`, `BelowDelete`); `PermissionKeysAuth.SettingsRead` and the others point at it, and the two services use it.
- `PermissionKeysAuth` keeps the `const string` names for use in attributes (`PermissionKeysAuth.SettingsUpdate`). Its `All` and `RenamedKeys` go. The static `SystemOnly` set is gone: a definition's `SystemOnly` flag is the source, `PermissionCatalog.SystemOnlyKeys` and `IsSystemOnly(key)` expose it, and `PermissionRepository`, `PolicyService`, `RoleService` and `MemberManagementService` get the catalogue injected. No framework key is System-only (D12), so the unit tests use a test-only definition and the integration tests the test host's `TestHostPermissions` (`platform.licenses.update`), registered through `AddPermissionDefinitions` like an application's.

## 4. The 30 definitions

Constants in `PermissionKeysAuth` follow the key: `RolesRead`, `RolesCreate`, `RolesUpdate`, `RolesDelete`, `RolesAssign`, `RolePoliciesCreate`, `RolePoliciesDelete`, `MembersRead`, `MembersCreate`, `MembersDelete`, `InvitationsRead`, `InvitationsCreate`, `InvitationsUpdate`, `InvitationsRevoke`, `JoinLinksRead`, `JoinLinksCreate`, `JoinLinksUpdate`, `JoinLinksRevoke`, `ScopesDelegate`, `PoliciesRead`, `PoliciesCreate`, `PoliciesUpdate`, `PoliciesDelete`, `PermissionsRead`, `SettingsRead`, `SettingsUpdate`, `SettingsDelete`, `SettingsBelowRead`, `SettingsBelowUpdate`, `SettingsBelowDelete`.

24 `auth.*` and 6 `settings.*` make 30. Users, tenants and System roles have no keys until something enforces them (D12).

### `requires` (R6.1)

| Key | Requires |
|---|---|
| `roles.create`, `update`, `delete` | `roles.read` |
| `roles.assign` | `members.read`, `roles.read` |
| `role-policies.create`, `delete` | `roles.read`, `policies.read` |
| `members.create`, `members.delete` | `members.read` |
| `invitations.create`, `update`, `revoke` | `invitations.read` |
| `joinlinks.create`, `update`, `revoke` | `joinlinks.read` |
| `policies.create`, `update`, `delete` | `policies.read`, `permissions.read` |
| `settings.update`, `delete` | `settings.read` |
| `settings.below.update`, `delete` | `settings.below.read` |
| `read` keys, `scopes.delegate` | nothing |

Rules for the text of each definition (R4), with two examples:

| | `settings.update` | `auth.roles.assign` |
|---|---|---|
| Name | Update Settings | Assign Roles |
| Description | Lets someone set a setting's value at the scope they are in, from a setting's page under Settings. Does not allow reading values (that needs Read Settings), clearing a value (Delete Settings) or changing settings in scopes below (the Below keys). Usually held with Read Settings. | Lets someone give a role to a member, or take it away, in the scope they are in, from Members or a role's page. Does not include the built-in Admin roles: Tenant Admin only goes to a Tenant Admin, System Admin only to a System Admin. Usually held with Read Members and Read Roles. |
| TranslatorNote | Label of a permission in a list of permissions and in a tooltip. "Setting" is a configuration value an administrator can change (not "settings" as in preferences); "scope" is where a value applies: the system, an organization or a project. Do not translate the key. | Label of a permission. "Role" is a named set of permissions given to a member; "Tenant Admin" and "System Admin" are fixed role names and stay untranslated. "Assign" means to give or take away, not to delegate work. |

## 5. Database

`Permission` gains `Resource` (string, 100), `AccessLevel` (int enum) and `Requires` (`List<string>`, kept as JSON text through a value converter, so it is the same on every provider and the SQLite unit tests run it). `TranslatorNote` is **not** stored. One migration `PermissionMetadata` adds the three columns with defaults (`''`, `0`, `'[]'`), as `ImplicitRoles` did; the seeder fills them on the first start.

`DefaultPermissionSeeder` (order 10, unchanged) now:
1. Reads `PermissionCatalog.All`.
2. Adds a row for each key that is missing.
3. Updates `Name`, `Description`, `Module`, `Resource`, `AccessLevel`, `Requires` of a present row when they differ (the key and id never change, so policies keep their permissions).
4. Logs one warning listing stored keys that no definition lists, saying that a dev reset is needed after an upgrade from before GU-118 (R2.4). It deletes nothing.

`RenameKeysAsync` and `PermissionKeysAuth.RenamedKeys` go.

## 6. The authorizer and the checks

### Settings (R3)

`SettingsAuthorizer` rules become one key per operation:

| Operation | At the scope | Above (nearest first) |
|---|---|---|
| read | `settings.read` | `settings.below.read` |
| set a value | `settings.update` | `settings.below.update` |
| clear a value | `settings.delete` | `settings.below.delete` |
| see every child in the tree | | `settings.below.read` or `auth.scopes.delegate` |

The `DecideAnyAsync` over several keys becomes a single `DecideAsync`; the rest of the walk is unchanged (a Deny at the scope refuses; a Deny above refuses; a System Admin passes; writes only at or below the request's scope; the setup-wizard exception keeps its allowlist). `manage-below` no longer lets someone see children: that needs a read key.

`ISettingsAuthorizer`: `CanManageAsync` becomes `CanUpdateAsync`, and `CanDeleteAsync` is added. `SettingNodeDto` keeps `CanEdit` (meaning: may set) and gains `CanDelete`; the web's **Clear** button follows `CanDelete`.

### The service interfaces

| Method | Was | Now |
|---|---|---|
| `IRoleService` List, Get, GetDefault, GetPolicies, GetPermissions | `roles.read` | `roles.read` |
| Create | `roles.write` | `roles.create` |
| Update, SetDefault, ClearDefault | `roles.write` | `roles.update` |
| Delete | `roles.delete` | `roles.delete` |
| AttachPolicy | `roles.write` | `role-policies.create` |
| DetachPolicy | `roles.write` | `role-policies.delete` |
| `IPolicyService` ListCatalog, GetModules, (new) GetResources | `permissions.read` | `permissions.read` |
| List, Get | `permissions.read` | `policies.read` |
| Create | `permissions.write` | `policies.create` |
| Update, SetPermissions | `permissions.write` | `policies.update` |
| Delete | `permissions.write` | `policies.delete` |
| `IInvitationService` List | `invitations.send` | `invitations.read` |
| Create / Resend / Revoke | `invitations.send` | `invitations.create` / `update` / `revoke` |
| `IJoinLinkService` List | `joinlinks.manage` | `joinlinks.read` |
| Create / Regenerate / Revoke | `joinlinks.manage` | `joinlinks.create` / `update` / `revoke` |
| `IMemberManagementService` members and effective permissions | `members.read` (+ `roles.read`, `permissions.read`) | unchanged |
| RemoveMember (checked in code at the scope) | `members.manage` | `members.delete` |
| AddMember, AddMembers, the candidates list (`CheckAddHereAsync`, in code) | `members.manage` | `members.create` |
| role grants (`RoleGrantPolicy`) | `roles.assign` | `roles.assign` |
| scope entry, directory, right finder | `scopes.manage-below` | `scopes.delegate` |

No behavior changes except what the table shows: a person who held `invitations.send` needed it for listing, and now needs `invitations.read` too (a dev reset recreates every policy anyway).

## 7. The catalogue API

`PermissionDto` and `PolicyPermissionEntryDto` gain `Resource`, `AccessLevel` (a number on the wire, 0 Read, 1 Write, 2 PermissionsManagement, like `PermissionEffect`) and `Requires`, a list of keys. Names are not added: the editor fetches the permissions it is missing with `multiValueFilters[key]` anyway (it needs their ids to add them), and that answer carries the names. `TranslatorNote` is not returned.

`GET /api/permissions` (needs `auth.permissions.read`): sort fields `name`, `key`, `module`, `resource`, `accessLevel`; filters `module`, `resource`, `accessLevel`, and `key` (multi-value, for "Add these"); the search is unchanged. System-only keys stay hidden. New `GET /api/permissions/resources?module=` returns the distinct resources, sorted, for the filter. Ordering by default is module, resource, access level, key.

## 8. The web app

- `PermissionKeys` (`features/access/permissions.ts`) is regenerated from the new constants; a unit test compares it with the API's list through the catalogue fixture so they cannot drift.
- `shellLinks.ts`: Invitations is enabled by `invitations.read`, Join links by `joinlinks.read`, Policies by `policies.read`, Members by `members.read` or `roles.assign` as before.
- Each action checks its own key: Invite needs `invitations.create`, Resend `update`, Revoke `revoke`; join links alike; Add members `members.create`; Remove member `members.delete`; New role `roles.create`; editing a role `roles.update`; attaching or detaching a policy `role-policies.create` or `delete`; New policy `policies.create`; saving a policy's permissions `policies.update`; Delete `policies.delete`; a setting's Set `settings.update`, **Clear** `settings.delete`.
- The refusal texts name the permission by key as today; GU-99 later swaps in the label.

### The policy editor (R7)

- **Available table:** new columns Resource and Access level; filters Module, Resource (the choices follow the module) and Access level; the address keeps `module`, `resource` and `level` with the other `available=` values (`toCatalogSearch`).
- **Add all N matching:** N is the filter's total (`totalRecords`). It fetches the pages (100 each) for the current filters and adds them; above 500 it is disabled with "Narrow the filters". It replaces "Add all N shown", which added the current page.
- **Roll-ups:** when a module is chosen, three buttons next to it: **Read only** (access level Read), **Read and write** (Read and Write), **Full access** (every level). Each fetches the module's permissions the same way and adds them as unsaved changes. All are undone by **Discard**; none is stored as such.
- **Requires:** `workingSet.ts` gains `missingRequires(ws, byKey)`: the keys named in `requires` of every Allowed permission in the set (saved, added, minus removed, minus Denied) that are not themselves in the set as Allowed. The "In this policy" row shows **Needs: Read Settings** (the name comes from the fetch of the missing permissions, the key meanwhile; tooltip with the key) and **Add these**; above Save a notice lists the missing ones, with **Add these (n)**, and says "This looks at this policy only; a role can hold other policies." **Add these** fetches the missing keys with `filters[key]=...` and adds them.
- **Summary:** the bar's "N allowed · M denied" gets a second line: "Read 4 · Write 3 · Permissions management 0", counted from the entries' access levels.
- Read-only for someone without `policies.update`, as today.

## 9. Tests

| Layer | What |
|---|---|
| Unit (framework) | `PermissionConvention` (shape, verbs, levels, cycles, self, unknown key); every definition of `AuthPermissionDefinitions` and `SettingsPermissionDefinitions` passes (the build-failing test of R1.2, R4.4); SystemOnly flags agree with the set (with a test-only definition); the settings authorizer for every key at the scope, above, with a Deny, and `settings.update` alone does not read; the seeder adds, updates text and logs the stale warning; the catalogue validator throws with the key named |
| Unit (Project Tracker) | the same test over Project Tracker's providers (none yet; the test runs and passes on an empty set, and fails the build the day a definition is added without text). Both tests find providers by reflection over the GroundUp and Project Tracker assemblies, so a new provider is checked without anyone remembering to list it |
| Integration | each endpoint is refused without its key and allowed with it (a table-driven test); the catalogue's filters, sort, paging and hidden System-only keys; `requires` and `resource` in the response; tenant isolation unchanged |
| Web unit | `missingRequires`; the roll-up key sets; address round trip of the new filters; the key table against the fixture |
| e2e | existing specs on the new keys; new `permission-keys.spec.ts` (Part 12) |

## 10. PRs

| PR | Content | Notes |
|---|---|---|
| 1 (118a-1) | Section 2 to 4: the types, the convention, the 30 definitions with their text and `requires`, the tests over them, the convention in CLAUDE.md and the project rules | New files only, nothing registered, no behavior change; this PR is where Rob reads every description |
| 2 (118a-2) | Sections 3, 5, 6 and 7: registration, seeder, migration, validator, the rename in code, the authorizer, DTOs, filters, framework tests; dev reset | One rename cannot be half-built, so this PR is large (about 50 files, mostly mechanical); the unit and integration suites all pass at its end |
| 3 (118b) | The web app on the new keys, e2e on the new keys, TESTING.md, the API guide | No new screens |
| 4 (110) | The editor (section 8), Part 12, `permission-keys.spec.ts` | |

Jira: GU-118 is PRs 1 to 3; GU-110 is PR 4 (its `requires` data is in PR 1, its validation and API fields in PR 2).

## 11. Gaps and risks

| # | Gap | Answer |
|---|---|---|
| G1 | PR 2 is far over the 15-file guide. | Unavoidable: constants, attributes and tests cannot be renamed half-way. PR 1 takes the part that can be reviewed alone (the texts); PR 2 is checked by the full suites and a table-driven "every endpoint needs its key" test. |
| G2 | A database from before this phase has the old keys and no new columns. | A migration adds the columns; the seeder warns about the stale keys; the dev reset is the supported path (no deployment exists). |
| G3 | Permission caches (per process, GU-47) hold decisions by key. | Restart after the reseed; nothing persists across restarts. |
| G4 | `settings.manage-below` used to let someone see child scopes. | It now takes `settings.below.read` (or `scopes.delegate`); TESTING.md Part 9.4 and the e2e policy are updated to give both the read and the update keys. |
| G5 | Built-in Admin roles hold "every key" by flag, not by list. | Unchanged; the new keys are covered with no data change. |
| G6 | Split keys mean existing policies in Part 5, 6, 9, 10 of TESTING.md and the e2e `createPolicy` calls need more keys (for example `invitations.read` with `create`). | Part of PR 3; the e2e helper takes the new key names. |
| G7 | `CreatePermissionDto` is unused outside its validator. | Its validator moves to the convention; the DTO stays until a story needs it. |
| G8 | An access level per key cannot say "Permissions management and Write" as AWS can. | One level, the more sensitive; extendable later (a flags value) without renaming keys. |
| G9 | The setup wizard calls settings writes with no user. | The allowlist exception is kept, now for `settings.update` at System only; `delete` has no exception (as today). |
| G10 | The editor's warning cannot see other policies of the same role. | It says so in the notice; a later step can warn on a role's effective permissions. |
| G11 | The seeder is in Data.Postgres and cannot use a catalogue in Services. | `PermissionCatalog` is in Auth.Core (section 3). |
| G12 | Two services in `GroundUp.Services` hard-code `"settings.read"`. | One `SettingsPermissionKeys` in `GroundUp.Core` (section 3). |
| G13 | The e2e helper `createPolicy` relies on the editor's labels (`Add ›`, `Search name, key or description`), and TESTING.md 6.3 on "Add all N shown". | PR 4 keeps those two labels and changes the third; the helper and Part 6 are updated in the same PR. |
| G14 | `MANUAL_TESTING.md` (the API guide) and `ARCHITECTURE.md` (34 mentions) and `BUILD_PHASES.md` (8) name old keys; about 30 older spec folders do too. | The first three are updated in PR 3; the older specs are history and are left as written. |
| G15 | Policies in TESTING.md Parts 9 and 10 and in the e2e specs use `settings.manage` and `settings.read-below`. | PR 3 changes them to `settings.update` (and `delete` where a test clears a value) and `settings.below.read`. |
| G16 | Nine planned keys guarded nothing (D12). | Dropped; each returns with the story that enforces it, written to the same standard. The catalogue shrinks from 22 old keys to 29 new ones, with no inert entry in the policy editor. |
| G17 | The first mapping read `members.manage` as "remove members" only; the code also used it to add members, so PR 2 left adding behind `members.delete`. | Found while wiring the web app. `auth.members.create` is its own key (Write, requires `members.read`); the web button, the docs and tests follow. |
