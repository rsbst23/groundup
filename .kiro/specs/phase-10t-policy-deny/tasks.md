# Tasks: Explicit Deny in Policies (GU-103)

## Gap analysis (requirements + design)

1. **Allow-only checks when attaching or granting.** `RoleService.AttachPolicyAsync` and `RoleGrantPolicy` checked every key of the policy or role. With Deny, that would demand holding the denied keys. Both now check Allow keys only (R8.1).
2. **A Deny lifted by other routes.** Detaching a policy, removing a role from a member, deleting a role with members, and removing a member all lift Denies. Each runs the hold check on the denied keys (R8.2). Removing a member from a child tenant matters most, because the parent's rights then flow down again.
3. **The explanation page's header.** The page needs the member's name and status, and a Pending member's roles have no effect. `GET /api/members/{userId}` is added (R8.3).
4. **Stale chain entries after a role change.** Evicting only `permissions:{user}:{tenant}` would leave hierarchy entries below that tenant stale. A per-user cache version fixes it (design section 4).
5. **Query counts include the SuperAdmin check.** R7.3 was corrected: a hierarchy miss is chain plus grants plus the SuperAdmin check, and a hit is only the SuperAdmin check.
6. **Constructors.** `PermissionSummaryDto` and `PolicyPermissionChangesDto` gain parameters with defaults, so existing constructions in tests keep compiling. `PolicyDetailDto.Permissions` changes element type; the JSON only gains `effect`.
7. **PR size.** 103a is over 30 files, so it is split into **103a-1** (data and evaluation) and **103a-2** (policy writes, hold checks, endpoints). The three PRs together cover what was planned for 103a and 103b.

## 103a-1: Data and evaluation (branch `phase-10/gu-103-policy-deny`)

- [x] 1. Effect, grants query, tenant chain
  - [x] 1.1 `PermissionEffect`; `PolicyPermission.Effect`; configuration; migration `AddPolicyPermissionEffect` (default 0); `PolicyPermissionDto.Effect`
  - [x] 1.2 `PermissionGrantDto`; `IUserRoleRepository.GetGrantsAsync(userId, tenantIds)` (one query, Active memberships, tenant not deleted, role and policy in the grant's tenant)
  - [x] 1.3 `ITenantAncestryQuery` (Auth.Data.Abstractions) and the Postgres implementation (recursive CTE, depth 32); registration
  - [x] 1.4 Integration tests: migration default, grants rows (roles without policies, Pending ignored, cross-tenant links ignored, several tenants), chain (order, unknown tenant, depth cap)
  - [x] 1.5 Build, run all suites, commit, stop for review
  - _Requirements: 1, 3.4, 4.2_

- [x] 2. Evaluator and PermissionService
  - [x] 2.1 `PermissionEvaluator` and `EffectivePermissions` (pure); unit tests for every rule in design section 3
  - [x] 2.2 `PermissionService` on the evaluator: current-tenant path (TenantAdmin query removed), `HasPermissionForTenantAsync`, `GetEffectivePermissionsAsync`; `PermissionSummaryDto.DeniedPermissions`; `/auth/me`
  - [x] 2.3 Cache: `CachedPermissions` with versions, chain entries, `tenant-chain:` entries; `PermissionCacheVersions` user version; `BumpUser` in `UserRoleChangedHandler` and `TenantAccessRevoker`
  - [x] 2.4 Unit tests (service paths, summary, cache and versions); integration tests (403 for a denied member, TenantAdmin passes, `/auth/me`, hierarchy on real tenants)
  - [x] 2.5 `CountingCommandInterceptor`, query-count fixture and collection (1,000 tenants, depth 5); current-tenant and hierarchy counts
  - [x] 2.6 Build, run all suites, commit, stop for review; PR 103a-1 info
  - _Requirements: 3, 4, 7.1 to 7.3_

## 103a-2: Policy writes, hold checks, endpoints (new branch after 103a-1 merges)

- [x] 3. Writing effects on policies
  - [x] 3.1 DTOs: `SetPolicyPermissionsDto` and `CreatePolicyDto` with `DeniedPermissionKeys`; validator (a key in both lists); `PolicyPermissionEntryDto`; `TenantPolicyDto.DeniedPermissionKeys`; `PolicyPermissionChangesDto.Changed`
  - [x] 3.2 `PolicyRepository.ReplacePermissionsAsync` with effects (update in place); detail and list projections; sort field `deniedCount`
  - [x] 3.3 `PolicyService.CreateAsync` and `SetPermissionsAsync`: both lists, hold check (D7), events including `EntityUpdatedEvent<PolicyPermissionDto>`
  - [x] 3.4 Unit and integration tests (both lists, effect change, 400, hold guard, list and detail fields)
  - [x] 3.5 Build, run all suites, commit, stop for review
  - _Requirements: 2, 8.1_

- [x] 4. Hold checks elsewhere, one member, explanation
  - [x] 4.1 `GetPermissionGrantsAsync` with effect; Allow-only checks in `RoleService.AttachPolicyAsync` (done in task 3, it reads the policy detail) and `RoleGrantPolicy`
  - [x] 4.2 `PermissionHoldGuard.CheckCanLiftDeniesAsync`; checks in detach policy, remove role from member, remove member (delete role needs none: a role with holders is refused already); `deniedBy` on role permissions
  - [x] 4.3 `IMemberManagementService.GetMemberAsync` and `GET /api/members/{userId}`
  - [x] 4.4 `GetEffectivePermissionsAsync` on the member service; `GET /api/members/{userId}/permissions` (field map, `tenantId` in the subtree, 404s)
  - [x] 4.5 Unit and integration tests for 4.1 to 4.4; explanation query count (20 and 500 keys)
  - [x] 4.6 Build, run all suites, commit, stop for review
  - _Requirements: 5, 8.1 to 8.3, 7.2, 7.3_

- [x] 5. Backend docs
  - [x] 5.1 ARCHITECTURE.md (evaluation, D4 and D5, hierarchy check, cost model, several instances, user version); API guide (policy body, one member, explanation, `/auth/me`)
  - [x] 5.2 Commit, stop for review; PR 103a-2 info
  - _Requirements: 7.5_

## 103b: Web (new branch after 103a-2 merges)

- [x] 6. Effects in the policy pages
  - [x] 6.1 API types and functions (`effect`, `deniedPermissionKeys`); `can()` with `deniedPermissions`
  - [x] 6.2 `workingSet.ts` with effects (`setEffect`, back to saved, `toRequest`); `PolicyEditorPage` toggle, Deny chip, changed marker
  - [x] 6.3 Policies list "N allowed · M denied"; role page counts per policy
  - [x] 6.4 Node tests; build, lint, test, commit, stop for review
  - _Requirements: 6.1 to 6.3, 8.4_

- [x] 7. Member permissions page and TESTING.md
  - [x] 7.1 API functions (`getMember`, `getMemberPermissions`); route `members.$userId.permissions.tsx`; `MemberPermissionsPage` (header, Pending banner, `ListTable` with effect chips and sources, URL state); **Permissions** action on the Members page
  - [x] 7.2 Node tests; build, lint, test
  - [x] 7.3 TESTING.md Part 6 (deny, refusal, explanation, remove the Deny)
  - [x] 7.4 Commit, stop for review; PR 103b info
  - [x] 7.5 Manual run (Rob, after PR #73): TESTING.md Part 6, including the new 6.8 — all as expected. Before the run, the local database lacked the `AddPolicyPermissionEffect` migration (the sample does not migrate `AuthDbContext` at startup), which made `/auth/me` fail after choosing an organization; applying it fixed that.
  - _Requirements: 6.4, 6.5, 7.4, 7.5_
