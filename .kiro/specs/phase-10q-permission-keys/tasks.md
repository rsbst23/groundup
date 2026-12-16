# Tasks: Consistent Permission Keys and Related Permissions (GU-118, GU-110)

Requirements and design are approved. One numbered task at a time: build, run the tests, commit, stop for review. PR boundaries are marked. Branch: `phase-10/gu-118-permission-keys` (the spec is on it already); each PR below gets its own branch from main after the one before is merged.

Conventions for every task: file-scoped namespaces, XML docs on public types, `sealed` where it fits, NSubstitute for mocks, test names `Method_Scenario_Result`. Dev environment resets (`.\scripts\dev-reset.ps1 -Force`, then start the API, then `.\scripts\dev-setup.ps1`) are approved in task 3 and task 5.

## PR 1: the vocabulary and the 29 definitions (new files only, no behavior change)

- [x] 1. Types, convention and catalogue (`GroundUp.Auth.Core`)
  - [x] 1.1 `PermissionAccessLevel`, `PermissionDefinition` (with `Module`, `Resource`, `Operation` read from the key), `IPermissionDefinitionProvider`
  - [x] 1.2 `PermissionConvention`: the key shape, `Standard` operations, `ExtraVerbs` (assign, delegate, revoke, each with its reason), the level rules, `IsValidKey`, `Validate(definition)`, `ValidateAll(definitions)` (duplicates, unknown `requires`, self, cycles with the path, text rules R4.4)
  - [x] 1.3 `PermissionCatalog` (merges providers; `All`, `Find`, validation result)
  - [x] 1.4 Unit tests: every rule, with a failing and a passing case each (shape, verb, level, duplicate, unknown requires, self, a three-key cycle, short or missing text)
  - [x] 1.5 CLAUDE.md and `.kiro` project rules: the convention, the verbs with reasons, the access levels, the description standard (R1.1, R4)
  - [x] 1.6 Jira: GU-118 to In Progress; add the phase entry to BUILD_PHASES.md
- [x] 2. The 29 definitions, with their texts
  - [x] 2.1 `SettingsPermissionKeys` in `GroundUp.Core` (`Read`, `Update`, `Delete`, `BelowRead`, `BelowUpdate`, `BelowDelete`)
  - [x] 2.2 `AuthPermissionDefinitions`: the 23 `auth.*` keys, each with Name, Description, TranslatorNote, access level, `requires` (design section 4)
  - [x] 2.3 `SettingsPermissionDefinitions`: the 6 `settings.*` keys
  - [x] 2.4 Tests: all definitions pass `ValidateAll`; providers found by reflection over the GroundUp assemblies; the same test in `ProjectTracker.Tests.Unit` over Project Tracker's assemblies (passes on an empty set); a test-only System-only definition for the flag
  - [x] 2.5 Nothing is registered yet: confirm the suites are unchanged
  - **Stop: Rob reads every description. Open the PR (new files only).**

## PR 2: the switch (one rename cannot be half-built; one commit when green)

- [x] 3. Registration, database, seeder and validator
  - [x] 3.1 `Permission` gains `Resource`, `AccessLevel`, `Requires` (`List<string>`); `PermissionConfiguration` (`text[]` in Data.Postgres only); migration `PermissionMetadata` (`GROUNDUP_DESIGN_CONNECTION` set; the snapshot updated)
  - [x] 3.2 `AddPermissionDefinitions<T>()` in `GroundUp.Auth.Services`; `AddGroundUpAuth()` registers both framework providers and `PermissionCatalog`
  - [x] 3.3 `DefaultPermissionSeeder`: add missing keys, update text and metadata of present rows, log the stale-keys warning, no deletion; remove `RenameKeysAsync` and `RenamedKeys`; tests
  - [x] 3.4 `PermissionCatalogStartupValidator` (hosted service): stops the application with a message naming each problem; tests
- [x] 4. The new keys in code
  - [x] 4.1 `PermissionKeysAuth`: the 30 constants with the new names; `All` removed; `SystemOnly` empty and still honored; the settings constants point at `SettingsPermissionKeys`; `SettingsService` and `SettingsTreeService` use `SettingsPermissionKeys`
  - [x] 4.2 `[RequiresPermission]` and in-code checks per the design's table (roles, role-policies, policies, invitations, join links, members, scope right finder, entry rule, directory); comments that name old keys
  - [x] 4.3 `SettingsAuthorizer`: one key per operation; `ISettingsAuthorizer.CanUpdateAsync` and `CanDeleteAsync`; `SettingNodeDto.CanDelete`; `SettingsTreeService`, `AllowAllSettingsAuthorizer`
  - [x] 4.4 Catalogue API: `Resource`, `AccessLevel`, `Requires` (`PermissionRefDto`, names from `PermissionCatalog` in `PolicyService`) on `PermissionDto` and `PolicyPermissionEntryDto`; sort and filter fields; `filters[key]` multi-value; `GET /api/permissions/resources?module=`; `CreatePermissionDtoValidator` uses `PermissionConvention.IsValidKey`
  - [x] 4.5 Update every existing unit and integration test that names a key (about 40 files); add: a table-driven integration test that every `[RequiresPermission]` endpoint is refused without its key and allowed with it; the authorizer matrix (at the scope, above, with a Deny; `settings.update` alone does not read); the catalogue's new fields and filters
  - [x] 4.6 Full unit and integration suites green; API stopped; dev reset and setup; the app starts with no stale-key warning
  - **Stop: Rob reviews. Open the PR (large, mechanical; list the groups in the description).**

## PR 3: the web app and the guides on the new keys

- [x] 5. Web, e2e and docs
  - [x] 5.1 `PermissionKeys`, `shellLinks.ts`, every button and page check on its own key (design section 8); the settings **Clear** button follows `canDelete`; types for the new DTO fields
  - [x] 5.2 A web unit test that `PermissionKeys` equals the catalogue's keys (fixture from the API)
  - [x] 5.3 e2e: `createPolicy` and every spec that names keys (`implicit-access`, `settings`, `scoped-access`, `scope-per-tab`, `addresses`); policies get the split keys they now need
  - [x] 5.4 TESTING.md (Parts 5, 6, 9, 10: key names, the extra read keys), `MANUAL_TESTING.md`, ARCHITECTURE.md, BUILD_PHASES.md; older spec folders are left as history
  - [x] 5.5 `vitest`, `tsc`, `eslint`, all e2e specs green
  - **Stop: Rob reviews. Open the PR.**

## PR 4: the policy editor, as AWS's (GU-110)

- [ ] 6. Editor
  - [ ] 6.1 Catalogue queries and the address: `resource`, `level` filters beside `module`; the Resources list for the filter
  - [ ] 6.2 Available table: Resource and Access level columns and filters; keep the labels `Add ›` and `Search name, key or description`
  - [ ] 6.3 **Add all N matching** (pages fetched, capped at 500) and the module roll-ups **Read only**, **Read and write**, **Full access** (unsaved, undone by Discard)
  - [ ] 6.4 `workingSet.missingRequires`; the **Needs:** note on a row; the notice above Save with **Add these (n)** and its "this policy only" sentence; Denied does not count as present; Save is never blocked
  - [ ] 6.5 The access-level summary under "N allowed · M denied"
  - [ ] 6.6 Web unit tests: `missingRequires` (allowed, denied, removed, added), roll-up sets, address round trip
  - [ ] 6.7 e2e `permission-keys.spec.ts` (Part 12): build a policy by access level, see the warning, add the missing key, save; update the helper and Part 6.3 for "Add all N matching"
  - [ ] 6.8 TESTING.md Part 12 "Permission keys and the policy editor"; README of e2e lists the spec
  - [ ] 6.9 All suites and e2e green
  - **Stop: Rob walks through Part 12. Open the PR.**

## Close

- [ ] 7. After the last merge: switch to main and pull; GU-118 and GU-110 to Done with a comment; tick this list; delete merged branches; next story from the backlog (GU-113)
