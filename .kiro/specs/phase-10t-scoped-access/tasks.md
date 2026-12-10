# Tasks: Scoped Access (GU-105)

Spec: [requirements.md](requirements.md), [design.md](design.md) (gap analysis in §12), [model.md](model.md).

Workflow: one numbered task group at a time; build, run every suite (unit, integration, sample, web), commit, stop for review. PR info at the end of each PR section. Baselines before GU-105: unit 2302, integration 738, sample 30, web 248.

Line endings: keep each file's existing style (Auth.Core and Data files CRLF, web LF, tests mixed).

## 105a-1: Shared levels (branch `phase-10/gu-105a-levels`)

Re-split while building task 1: replacing the entity changes the EF model, so the sample migration and the removal of the level write endpoints moved into task 1. The settings migrations carry rows over (keys from names, System values to the fixed id), so the dev reset script moved to 105b-1, where the auth tables cannot be migrated.

- [x] 1. Level entity, registration, sync and migration
  - [x] 1.1 Core: `ScopeLevel` (replaces `SettingLevel`; `ParentLevelId`, `Key`, `InheritsRoles`, `AllowsNesting`), `ScopeLevelDto` (replaces `SettingLevelDto`), `ScopeLevelKeys`, `ScopeLevelDefinition`, `IScopeLevelRegistry`; Data.Abstractions: `IScopeLevelRepository`; `SettingDefinitionLevel.LevelId`/`Level`
  - [x] 1.2 Data.Postgres: `ScopeLevelConfiguration` (table `ScopeLevels`, unique `Key`, parent FK `Restrict`); settings configurations point at it
  - [x] 1.3 Repositories: `ScopeLevelRepository` (sync in one transaction, one retry on a concurrent insert); Services: `ScopeLevelRegistry` (lazy load, empty table not cached, `Invalidate`), `AddGroundUpScopes(...)` builder (`AddLevel`, `WithoutTenantLevel`), `ScopeLevelOptionsValidator` on start (keys, names, built-in keys, parents, cycles). `WithHierarchy<T>` and "a hierarchy per level" come with the hierarchies in task 3
  - [x] 1.4 `ScopeLevelSeeder` (Order 1: insert, update, warn on unregistered rows); `DefaultSettingLevelSeeder` removed; `AddGroundUpSettings` calls `AddGroundUpScopes()`; sample seeders read levels by key
  - [x] 1.5 Level writes removed: `ISettingsAdminService`/`ISettingsAdminRepository` create, update, delete; `CreateSettingLevelDto`, `UpdateSettingLevelDto`; `SettingLevelsController` keeps `GET`
  - [x] 1.6 Sample migration `ScopeLevels`: renames `SettingLevels` (rows and ids kept), keys from names (duplicates get an id suffix), Tenant flags, `SettingDefinitionLevels.LevelId`
  - [x] 1.7 Tests: options and validator, sync on SQLite, registry, seeder, registration; Postgres sync, four concurrent syncs, migration from the old schema with links kept; existing tests moved to `ScopeLevel`
  - [x] 1.8 Build, run all suites, commit, stop for review
  - _Requirements: 1.1 to 1.3, 1.6; design §2.1, §2.2_

- [x] 2. Settings on keys and the fixed System scope
  - [x] 2.1 Name lookups become key lookups (design §2.3 table): `ISettingsRepository.GetLevelIdByKeyAsync`/`GetLevelKeyByIdAsync` replace the name lookups (one read per write, so `SettingsService` keeps its constructor); `SettingsAuthorizer`, `SessionPolicyProvider`, `SessionPolicyWriteValidator`, `SetupWizardService`
  - [x] 2.2 `SettingWriteContext.LevelKey`; `ISettingsAuthorizer` and `ISettingScopeOwnerResolver` by key; `EnsureSettingDefinitionRequest.AllowedLevelKeys`; `DefaultAuthSettingsSeeder`
  - [x] 2.3 `ScopeIds.System`; `SettingScopeEntry(Guid LevelId, Guid ScopeId)`; `SettingValue.ScopeId`, `SettingValueDto.ScopeId` and `SettingChangedEvent.ScopeId` non-null; `SetAsync` stores a System value under `ScopeIds.System` (an empty scope is still accepted there), 400 for another scope at System or no scope at another level
  - [x] 2.4 Sample migration `SettingValueScopeRequired`: null System scopes set to `ScopeIds.System` (newest kept when there were several), unreachable null-scope rows at other levels removed
  - [x] 2.5 Tests: scope rules in `SetAsync`, key lookups, the migration on Postgres (duplicates, unique index now holding), `PUT` without a scope at Tenant; settings integration tests use the real System and Tenant levels; API guide SQL updated
  - [x] 2.6 Build, run all suites, commit, stop for review; PR 105a-1 info. Starting the sample (it migrates the dev database) is left to Rob
  - _Requirements: 1.4, 1.5, 10.1, 10.3; design §2.3, §3.4 (settings part)_

## 105a-2: Hierarchy, chain and current scope (new branch after 105a-1 merges)

- [x] 3. Scopes, hierarchies and the chain
  - [x] 3.1 Core: `ScopeRef`, `ScopeNodeInfo`, `ScopeNode`, `ScopeChain` (with `OwningTenant`), `ScopeNodePages`, `IScopeHierarchy` (with `GetAncestorsAsync`), `IScopeChainService`, `ICurrentScope`
  - [x] 3.2 Services: `SystemScopeHierarchy`, `FlatTenantHierarchy`, `ScopeChainService` (level rules, nesting, depth 32, 15-minute cache, `Evict`, stand-in never wins), `DefaultCurrentScope`, `ScopeHierarchyStartupCheck`, `AddScopeHierarchy<T>()`
  - [x] 3.3 Auth: `TenantScopeHierarchy` in `GroundUp.Auth.Data.Postgres` (one recursive query with names; deleted tenants and the System tenant row are not scopes), registered by `AddGroundUpAuthPostgres`. The `tenant-chain:` cache moves to the chain service in task 7
  - [x] 3.4 Sample: Workspace level (`InheritsRoles = false`) and `WorkspaceScopeHierarchy` over `Project` (renamed `Workspace` in task 9b)
  - [x] 3.5 `DefaultScopeChainProvider` built on `ICurrentScope` and the chain service (full chain; falls back to the scope and System)
  - [x] 3.6 Unit tests: chain rules, cache, hierarchy selection, current scope, settings chain, startup check; integration tests: Tenant and Workspace hierarchies, children paging and search (995 sibling tenants, 10,000 workspaces), chain query counts (2 cold, 0 warm from a workspace; 1 from a tenant)
  - [x] 3.7 Build, run all suites, commit, stop for review
  - _Requirements: 2, 3.1; design §3_

- [x] 4. Scope in the token
  - [x] 4.1 `scp` claim (`ScopeClaim`, added by `AuthSessionService` through `TokenService`'s additional claims); `JwtCurrentScope` (parse, fall back, log), which `AddGroundUpAuth` registers in place of the default; `FixedCurrentScope` (G5) in `GroundUp.Services/Scopes`
  - [x] 4.2 `AuthSessionService.SetScopeAsync` and `POST /auth/set-scope`; set-tenant clears `scp`; refresh (endpoint and middleware) keeps `scp` while the scope still exists under `tid`, else drops it. Memberships are still per tenant at this point, so the interim check is an Active membership in the scope's owning tenant (no SuperAdmin bypass); the System scope cannot be selected until 105b. Task 9 replaces it with the final rule (membership at the scope, System Admin, or a counted role)
  - [x] 4.3 `/auth/me` `scope` (chain with names; interim G4: `null` for a tenantless session); `GET /auth/me/scopes` (levels below Tenant; parent at the level's parent level; interim: every child, for a member of the parent's owning tenant)
  - [x] 4.4 Unit tests (claim round trip, parse failures, set-scope refusals, refresh, list, describe, controller); integration tests (set-scope into a workspace, back to the tenant, unknown scope 404, foreign tenant's workspace 403, System 400, refresh keeps and drops `scp`, picker list, tenantless `scope: null`)
  - [x] 4.5 Build, run all suites, commit, stop for review; PR 105a-2 info
  - _Requirements: 3.2 to 3.6; design §6, G4, G5_

## 105b-1a: Auth data model (new branch after 105a-2 merges; task 5 alone, agreed with Rob)

- [x] 5. Scoped auth tables
  - [x] 5.1 Entities: `Membership` (was `UserTenant`, with `LevelId`, `ScopeId`, `ParentMembershipId`); `Role` (owner scope, assignable level, `IsBuiltIn`; `TenantId` removed; `RoleType` kept until 105c, design §4.5); `Policy` (owner scope); `UserRole` (scope); mappers. DTOs keep their shapes (the bridge, design §4.5)
  - [x] 5.2 Configurations, indexes and unique keys (design §4.1); auth migration `ScopedAccess` with the empty-table guard; `scripts/dev-reset.ps1` and TESTING.md "Resetting the dev environment" (moved here from 105a-1)
  - [x] 5.3 Seeders: System tenant, `FullAccess` policy and SuperAdmin row removed; `LevelAdminSeeder` (one built-in Admin per level, owned at System); `AuthRoleNames.AdminOf`. The names stay SuperAdmin and TenantAdmin until 7.4 (design §4.5)
  - [x] 5.4 The tenant bridge so the solution builds and behaves as before (design §4.5): `TenantScopedRepository`, `AuthScopeLevels`, the shared Tenant Admin in tenant role lists, provisioning grants it instead of creating a role, built-in roles cannot be changed, `HasSystemLevelAsync`
  - [x] 5.5 Integration tests: migration (tables, guard), unique keys, parent link restrict, seeders idempotent; earlier migration tests pinned to the last migration before this one
  - [x] 5.6 Build, run all suites, commit, stop for review; PR 105b-1a info

## 105b-1b: Scoped repositories (new branch after 105b-1a merges)

  - _Requirements: 4.1, 4.2, 4.4, 4.7, 5.1, 6.1, 7.5, 10.1; design §4.1, §4.2_

- [x] 6. Scoped repositories (added next to the bridge methods, which services keep using until tasks 7 to 9; design §4.5)
  - [x] 6.1 `ScopedQueries`; `RoleRepository` and `PolicyRepository` `ListAtAsync` and `GetAtAsync` at a chain (`ScopedRoleDto`, `ScopedPolicyDto`: owner fields, `isInherited`, `ownerLevel` and `assignableLevel` filters by key); a role assignable only above the scope is not listed there; usage counts at every scope (G8)
  - [x] 6.2 `IMembershipRepository` / `MembershipRepository` (`MembershipDto`; get, list per user, member list per scope, add with parent link, status, subtree) and `IMembershipTreeQuery` in the data project (recursive CTE, `FOR UPDATE` row locks for G11)
  - [x] 6.3 `UserRoleRepository.GetScopedGrantsAsync(userId, scopeIds)` (`ScopedGrantDto`), `IsSystemAdminAsync`, `GetHolderIdsAtAsync` (G9). `PermissionGrantDto` and the tenant `GetGrantsAsync` go in task 7 with the evaluator
  - [x] 6.4 `MergePendingUserAsync` matches by level and scope and re-points the dropped membership's children (G6); `/auth/me/tenants`, set-tenant and sign-in see Tenant-level memberships only (G10; under the bridge, all but the System membership)
  - [x] 6.5 Integration tests for each repository method (Active-membership gate, Pending ignored, subtree, lock, merge cases), in their own database; unit tests for G10
  - [x] 6.6 Build, run all suites, commit, stop for review; PR 105b-1b info
  - _Requirements: 4.5, 5.1, 6; design §4.3, G6, G8 to G11_

## 105b-2: Permission check at a scope (new branch after 105b-1 merges)

- [ ] 7. Evaluator, service and cache
  - [x] 7.1 Counted scopes (design §5.1); `PermissionEvaluator` on scopes and `IsBuiltIn` admins
  - [x] 7.2 `PermissionService`: `HasPermissionAtScopeAsync`, `GetEffectivePermissionsAsync(scope)`, `HasPermissionAsync` at `ICurrentScope`, summary, `IsSystemAdminAsync` first (D18); `HasPermissionForTenantAsync` and the system-role methods removed; callers updated
  - [x] 7.3 Cache keys and versions by scope (full-chain versions, §5.5); event handlers bump by scope (G2); the permission check reads chains from `IScopeChainService` (the GU-103 `tenant-chain:` cache and `ITenantAncestryQuery` go)
  - [x] 7.4 `[RequiresSystemAdmin]` replaces `[RequiresRole(SuperAdmin)]`; interceptor; rename SuperAdmin to System Admin in code and messages
  - [x] 7.5 `settings.manage` key rename (catalogue, seeder, authorizer)
  - [x] 7.6 Unit tests (counted scopes, evaluator rules per scope, System Admin everywhere including a workspace, cache invalidation from an owner at System); integration tests (parent tenant's role in a child tenant, not in a workspace; Deny at a child; set-scope with an inherited role); query counts (design §9)
  - [ ] 7.7 Build, run all suites, commit, stop for review; PR 105b-2 info
  - _Requirements: 5.2 to 5.7, 7.6, 8; design §5.1, §5.2, §5.5, §5.6, G2_

## 105b-3: Granting, membership and lifecycle (new branch after 105b-2 merges)

- [ ] 8. Granting and last admin
  - [x] 8.1 `RoleKinds`; `RoleGrantPolicy` (assignable level, `NOT_A_MEMBER`, upward search, hold check at A, rules with scope); `UserRoleService` without `EnsureMembershipAsync`, with the scope
  - [x] 8.2 `LastAdminGuard` (System and top-level scopes)
  - [x] 8.3 Role and policy services at any scope: `TENANT_REQUIRED` checks removed (G3), owner checks, attach policies owned above, `SystemOnly` rule (§5.6)
  - [x] 8.4 Unit and integration tests (every rule in §5.3; attaching an owned-above policy; System-only policy refused on a tenant role)
  - [ ] 8.5 Build, run all suites, commit, stop for review
  - _Requirements: 4.3, 4.5, 4.6, 7.1 to 7.3; design §5.3, §5.6, G3_

- [x] 9. Membership, lifecycle and flows
  - Split with Rob into 9a (9.1, 9.1a, 9.1b), 9b (9.2) and 9c (9.3 to 9.5), with a review after each
  - [x] 9.1 Membership at a scope, in `IMemberManagementService` (agreed with Rob; `IMembershipService` stays the user's own): add at a scope (parent gate, none directly under System), System members by email, remove and leave with cascade (one transaction, locks; grants lock the membership too), `ScopeAccessRevoker`
  - [x] 9.1a Set-scope and set-tenant use the final rule (design §6); the picker lists every child for someone who may manage below, else their memberships; `/auth/me` shows System to System Admins and members (G4)
  - [x] 9.1b `auth.scopes.manage-below` (agreed with Rob): a right found above S counts only with this key there; used by role grants (8a's `RoleGrantPolicy`), member add and remove, and entering a scope
  - [x] 9.2 `IScopeLifecycleService` (created: membership and Admin; deleted: cleanup); organization provisioning; sample `WorkspaceService` create and delete (the sample's `Project` renamed `Workspace` first, agreed with Rob)
  - [x] 9.3 Flows add the membership first: invitations and join links (role rule G1, Pending rule G7), `DefaultRoleAssigner`, setup wizard and identity bootstrap (System membership, System Admin)
  - [x] 9.4 Unit and integration tests (parent gate, top-level direct add refused, cascade, first admin of a workspace, invitation with a System-owned role, rejoin keeps children Inactive, setup wizard first admin)
  - [x] 9.5 Build, run all suites, run the reset script and the setup wizard by hand, commit, stop for review; PR 105b-3 info
  - _Requirements: 6, 7.4, 7.5; design §5.4, §7, G1, G7_

## 105c-1: API and docs (new branch after 105b-3 merges)

- [x] 10. Endpoints
  - Split with Rob into 10a (10.1) and 10b (10.2, 10.3), with a review after each
  - [x] 10.1 Roles and policies endpoints (§8.1 rows); members at the current scope (list, add, remove; assign and remove roles with `?level=&scope=`; permissions at a scope)
  - [x] 10.2 `api/system/members`; `api/scopes/levels`; `api/scopes/{levelKey}/{scopeId}/children`
  - [x] 10.3 Sample integration tests over HTTP (role and member endpoints, error codes); the three setups of D3 at the service level against Postgres (agreed with Rob)
  - [x] 10.4 Build, run all suites, commit, stop for review
  - _Requirements: 9.1 to 9.4, 9.6; design §8.1_

- [x] 11. Docs
  - [x] 11.1 ARCHITECTURE.md (levels, hierarchy, access versus isolation, counted chain, granting, membership, cost, renames); API guide (the Swagger reference, from the endpoints' XML docs); BUILD_PHASES.md; model.md in step
  - [x] 11.2 Commit, stop for review; PR 105c-1 info
  - _Requirements: 11.5_

## 105c-2: Web console (new branch after 105c-1 merges)

- [x] 12. Mockups
  - [x] 12.1 SVG mockups: scope picker, roles list with owners, members page with add member, System members page; review with Rob before building
  - Agreed with Rob: the picker is a tree with search, and each part of the top-bar path enters that scope; roles show "Defined in" and "For" (people here, or each level below), and the create dialog asks "Who is this role for?"; the Application/Workspace type leaves the UI; members open a slide-out panel (details, roles here, permissions, remove); Add members is a bulk add with an optional role, where the people who can be added are added and the dialog lists who failed and why
  - Follow-up stories: GU-108 (code-defined roles), GU-109 (invitations for levels with membership rule None)
  - _Requirements: 9.5_

- [x] 13. Web pages
  - [x] 13.0 Backend for the agreed pages: a membership rule per level (`Parent`, `AnyAncestor` default, `None`) set at level registration, used by the add check and by the cascade (under AnyAncestor a membership below ends only when no Active membership remains above); a tree of the scopes the caller may enter, loaded a branch at a time, with search; the people who can be added at the current scope; bulk add with an optional role, returning who was added and who failed and why; tests. Also fixed: a role granted at a workspace was stored with the Tenant level id (`IUserRoleRepository.AddAtAsync` now writes the scope's own level)
  - [x] 13.1 API types and functions; session `scope`; scope picker in the top bar (the path with links, CHANGE opens a tree with search; branches load on open)
  - [x] 13.2 Roles and policies pages (owner, inherited, assignable level); members page (add, roles at this scope); System members page; permissions page scope selector; renames in the UI
  - 13.2a done: roles and policies pages show "Defined in" and "For" (with header help); rows defined above are read-only (actions disabled with the reason); the create dialog asks "Who is this role for?"; the Application/Workspace type is gone from the UI; `PolicyDetailDto.OwnerScopeId` lets the policy editor show an inherited policy read-only
  - 13.2b done: members page with a details panel (roles here, add or remove a role given at this level, permissions, remove), a notice for levels that do not inherit roles, and bulk add (candidates from the scopes the level rule accepts, select all, optional role, who failed and why)
  - Agreed with Rob (13.2b): reads and other checks stay at the scope itself. `auth.scopes.manage-below` lets a holder above enter a scope below and add or remove its members and grant roles there, nothing more; other rights below need a role given there, or new explicit "below" permissions added later if wanted
  - Add-only access (agreed with Rob): without auth.members.read the Members page still offers Add members to someone who may add there; `GET /api/members/grantable-roles` lists the roles the caller may give at the current scope; "Permission needed" explains why roles above do not count at a level that does not inherit
  - 13.2c done: System members page (add by email, System roles from the System scope, remove; nav item for System Admins), the permissions page's scope selector (`?at=`), SuperAdmin/TenantAdmin wording replaced by System Admin/Tenant Admin
  - [x] 13.3 Web tests; `npx tsc -b --noEmit`, `npm run lint`, `npm test`, `npm run build`
  - [x] 13.4 TESTING.md part for scoped access (child tenant, workspace, inherited Admin, explicit workspace access, System members), run by hand with Rob
  - 13.4 done as TESTING.md Part 7 and a Playwright script of it (agreed with Rob): `samples/GroundUp.Sample.Web/e2e/scoped-access.spec.ts`, 11 steps in a real browser against the dev stack (`npm run e2e`). The tests create verified Keycloak accounts through the admin API and never register through Keycloak's form, so no email is sent (the dev .env points Keycloak at real SMTP). Found and fixed on the way: the picker opened only the path to the current scope, so a person's own workspace stayed hidden under a closed branch; open branches now always load their children; `/auth/me` gains `isSystemAdmin` (a System session's token has no role claims). The scope picker gets New workspace; `scripts/dev-add-child-org.ps1` adds a child organization
  - [x] 13.5 Build, run all suites, commit, stop for review; PR 105c-2 info (merged as PR #84 and PR #85)
  - _Requirements: 9.5, 11.4, 11.5; design §8.2_

## After GU-105

- Revise the GU-91 requirements (`.kiro/specs/phase-10t-web-settings/requirements.md`, uncommitted) against GU-105: hierarchy and current scope come from GU-105; settings authorization moves onto `HasPermissionAtScopeAsync`; the System row uses the fixed id.
- Jira: GU-105 Done; comment on GU-101 that scoped grants are built centrally and case databases remain its question.
- Jira (unreachable when GU-105 merged): create the two stories in `follow-up-stories.md` under GU-85, then delete that file; GU-108 and GU-109 exist.
- CLAUDE.md: checked, no old role names left (done).
