# Tasks: Settings Pages (GU-91)

Requirements: [requirements.md](requirements.md). Design: [design.md](design.md). One task group at a time; build, test and commit after each, then stop for review.

## PR 91a: Authorization

- [x] 1. Permissions and the settings authorizer
  - [x] 1.1 `settings.read-below` and `settings.manage-below` in `PermissionKeysAuth` and the catalogue (design §2.1); `IPermissionService.GetDecisionAtScopeAsync` (Allowed, Denied, NotGranted), `HasPermissionAtScopeAsync` built on it
  - [x] 1.2 `ISettingsAuthorizer`: `CanReadAsync`, `CanManageAsync`, `SeesAllChildrenAsync`; `AllowAllSettingsAuthorizer`; `SettingsAuthorizer` with the rule of §2.3 and read-only above (§2.4); `ISettingScopeOwnerResolver` and the current-tenant rule removed
  - [x] 1.3 Reads checked in `SettingsService` (§2.5): attributes removed from the read methods, `PERMISSION_REQUIRED` refusals; the startup validator
  - [x] 1.4 Unit tests (§10, 91a); integration tests for writes and reads across the hierarchy (Tenant Admin in a workspace, `settings.manage` at a workspace only, `settings.manage-below` with a Deny at one workspace, a child tenant, a scope above refused); ARCHITECTURE.md; all suites; commit; PR info
  - _Requirements: 1, 7.1, 7.2_

## PR 91b-1: Resolution and write checks

- [x] 2. One-query reads and the backend fixes
  - [x] 2.1 `ISettingsRepository.GetValuesAsync(definitionIds, entries)` (§3); `GetAsync<T>`, `GetAllForScopeAsync`, `GetGroupAsync` use it; `GetValueAsync` loop and the unfiltered read removed
  - [x] 2.2 `SettingValueValidator` (data type, options, multiple); empty value deletes; scope fits level; event masking; `IsVisible` in lists (§5)
  - [x] 2.3 `CustomValidatorType` removed, with the sample's migration; `DeleteValuesForScopeAsync` and the sample's `WorkspaceService` calling it
  - [x] 2.4 Unit tests (§10, 91b); integration tests (empty deletes, type checks over HTTP, scope fits level, workspace delete removes values, the migration); query counts for a single key at depth 5; all suites; commit; PR info
  - _Requirements: 2, 4.1 to 4.6, 4.8, 7_

## PR 91b-2: Endpoints and paged lists

- [ ] 3. The chain and children endpoints, paged lists
  - [ ] 3.1 `SettingNodeDto`, `SettingChainDto`; `GET /api/settings/{key}/values` (§4.2)
  - [ ] 3.2 `ISettingsScopeBrowser` (default and auth implementations); `GET /api/settings/{key}/values/children` with `overridesOnly` (§4.3)
  - [ ] 3.3 Paged `GET /api/settings`, definitions and groups (§6, `ListFieldMap`s); `ResolvedSettingDto.SourceLevelKey` and `SourceName`
  - [ ] 3.4 Integration tests (chain masking and unreadable entries, children with `settings.read-below` and members only, `overridesOnly`, `404` outside the subtree, two scopes with one token, paged lists); query counts for a list page and a children page with about 10,000 workspaces; the API guide's Part 11 and 14.4; all suites; commit; PR info
  - _Requirements: 3, 4.7, 7_

## PR 91c: Settings pages

- [ ] 4. Mockups: the list and the key's page (above, here, below; a secret, a multi-select, a level not allowed, a value not readable). Stop for review.
- [ ] 5. The list page and the demo settings
  - [ ] 5.1 `DevSettingsSeeder` demo group (§8.4)
  - [ ] 5.2 `api/settings.ts`; `routes/s.$scope/settings.index.tsx` with `ListTable`; `samePageIn` keeps `settings/{key}` and `settings/admin`
  - [ ] 5.3 Web tests; `tsc`, lint, test, build; commit
  - _Requirements: 5.1, 5.5, 5.6_
- [ ] 6. The key's page
  - [ ] 6.1 `routes/s.$scope/settings.$key.tsx`: header, the chain above as links, the tab's scope and its children per level (pages, search, Only show overrides)
  - [ ] 6.2 Editors by data type with `toEditorValue` / `fromEditorValue`; secrets, read-only, levels not allowed, values not readable
  - [ ] 6.3 Web tests (conversions, tree state, URL state); TESTING.md Part 9 and its Playwright spec; all suites; commit; PR info
  - _Requirements: 5.2 to 5.4, 7.4_

## PR 91d: Admin pages

- [ ] 7. Settings admin
  - [ ] 7.1 `routes/s.$scope/settings.admin.tsx`: Definitions, Groups, Levels (read-only); navigation item for System Admins
  - [ ] 7.2 The definition form (§9) and the group form; refusals through ErrorPanel
  - [ ] 7.3 Web tests; Playwright (Sam creates a definition, Alice sees it in the list); TESTING.md; BUILD_PHASES.md; all suites; commit; PR info
  - _Requirements: 6, 7.5_

## After GU-91

- Jira: GU-91 Done; BUILD_PHASES verification.
