# Requirements: Explicit Deny in Policies (GU-103)

## Context

GU-91 (settings pages) needs "a parent tenant's permission covers its child tenants unless the child explicitly denies it". The permission system can only grant today. GU-103 adds an explicit Deny, following AWS IAM, and a check that walks the tenant hierarchy. Settings will be its first user.

What exists (checked):
- `PolicyPermission (PolicyId, PermissionId)` with a unique index on the pair. There is no effect.
- `PermissionService` builds one flat set of granted keys per user and tenant, through user roles, then role policies, then policy permissions, one query per role and per policy. It caches `CachedPermissions(Version, Keys)` under `permissions:{userId}:{tenantId}`, versioned per tenant (`PermissionCacheVersions.Bump`), with a 15-minute TTL.
- SuperAdmin and TenantAdmin (by role name, in the current tenant) skip the set and are allowed everything.
- Every check uses the current tenant (`ITenantContext`). Nothing walks `Tenant.ParentTenantId`.
- `/auth/me` returns `allPermissions` and `permissions`. The web app's `can()` uses only those two.
- `PUT /api/policies/{id}/permissions` takes `{ permissionKeys }`. `PermissionHoldGuard` refuses adding a key the caller does not hold (`PERMISSION_NOT_HELD`).
- The policy editor (`/policies/$policyId`, GU-97d) adds and removes keys from a working set.

## Decisions (with Rob)

| # | Decision |
|---|---|
| D1 | The effect lives on `PolicyPermission`: Allow or Deny, as in AWS IAM policy statements. |
| D2 | AWS evaluation: an explicit Deny wins over any Allow. Without an Allow the answer is no (implicit deny). |
| D3 | Across the tenant hierarchy, a Deny anywhere in the chain wins, even when a child tenant allows. A child with no grant inherits the parent's Allow. |
| D4 | Deny never applies to SuperAdmin, in the same way IAM policies don't restrict the AWS root user. |
| D5 | A Deny in tenant T does not restrict T's own TenantAdmins, because they could remove it. In T it restricts everyone else, including a parent tenant's admin whose rights flow down. |
| D6 | One effect per key per policy. The unique index stays. Allow and Deny of the same key can meet across policies or roles, and then Deny wins. |
| D7 | Adding a Deny needs only `auth.permissions.write`. Removing a Deny, or turning it into an Allow, needs the same hold check as adding an Allow. |
| D8 | The API stays compatible: `permissionKeys` (Allow) stays and `deniedPermissionKeys` is added. A key in both lists is 400. |
| D9 | `/auth/me` gains `deniedPermissions`. `can()` means not denied, and either all permissions or the key is listed. |
| D10 | Users must be able to see the effective permission and where it comes from, so they understand why something is allowed or denied. |
| D11 | Tenant granularity for now. A workspace follows its tenant. Per-workspace grants belong to GU-101. |
| D12 | Two PRs: **103a** backend, **103b** web. |
| D13 | A check's cost depends on the depth of the chain, not on the number of tenants or workspaces. Query-count tests keep it that way. |
| D14 | The permission cache stays per process. On several instances, a change takes effect elsewhere when the entry expires (up to the TTL). This is documented now and solved by the GroundUp.Caching module (Redis). |

## Requirements

### Requirement 1: The effect on a policy permission (103a)

1. `PolicyPermission` gains `Effect` (`PermissionEffect`: `Allow = 0`, `Deny = 1`). A migration adds the column with default Allow, so every existing link keeps its meaning.
2. The unique index on `(PolicyId, PermissionId)` stays (D6).
3. `PolicyDetailDto` lists each permission with its effect. `TenantPolicyDto` gains `deniedPermissionKeys` next to `permissionKeys` (Allow only).
4. The System tenant's FullAccess policy and the seeders keep Allow.

### Requirement 2: Setting a policy's permissions (103a)

1. `SetPolicyPermissionsDto` and `CreatePolicyDto` gain `deniedPermissionKeys` (optional, default empty). `permissionKeys` keeps meaning Allow, so existing callers are unchanged.
2. A key in both lists is 400 and names the key. Unknown and System-only keys are refused in either list, as today.
3. The replace compares (key, effect). A key that changes effect updates its link rather than deleting and re-adding it, and counts as a change for events and the cache version.
4. Hold guard (D7): the keys checked are the Allow keys that are new, plus the keys that were Deny and are now Allow or gone. New Deny keys and removed Allow keys are not checked.
5. Events and the cache bump work as today. `PolicyPermissionDto` carries the effect.

### Requirement 3: Permission checks in the current tenant (103a)

1. `HasPermissionAsync` and `HasAnyPermissionAsync` keep their signatures. For a user who is neither SuperAdmin nor the current tenant's TenantAdmin, a key is granted when an Allow for it exists and no Deny does, over all the user's roles in the current tenant (D2).
2. SuperAdmin (D4) and the current tenant's TenantAdmin (D5) are allowed everything, as today.
3. The cache stores the allowed and denied keys of each user and tenant, keyed and versioned as today. SuperAdmin is still not cached. TenantAdmin is cached as an "all permissions" flag from the same grants query, never as a key set, so new permissions are still covered without a reload.
4. The permissions are loaded with one query per tenant (roles, then policies, then permissions with their effect) instead of one per role and per policy.
5. `GetPermissionSummaryAsync` and `PermissionSummaryDto` gain `DeniedPermissions` (sorted). `Permissions` lists only keys that are granted, so denied keys are left out. SuperAdmin and TenantAdmin keep `AllPermissions = true` with both lists empty.
6. `PermissionHoldGuard` treats a denied key as not held.

### Requirement 4: The hierarchy check (103a)

1. `IPermissionService` gains a check for a given tenant: "does user U hold permission P for tenant T". It does not use the current tenant.
2. The chain is T, then its parents through `ParentTenantId`, up to the top. A cycle or more than 32 levels stops the walk and the answer is no, with a warning logged.
   - `ParentTenantId` cannot change after a tenant is created, so a tenant's chain is cached until the tenant is deleted. A cached chain survives permission changes.
   - On a miss, the chain is loaded with one query. The user's grants in all tenants of the chain are loaded with one more query (`TenantId IN (chain)`).
3. Evaluation (D2, D3, D5):
   - SuperAdmin is allowed.
   - At each tenant in the chain, the user's grants come from their roles there, held through an Active membership, as today. If the user is that tenant's TenantAdmin, it counts as Allow for every key.
   - A Deny for P from any tenant in the chain refuses, with one exception: a Deny in tenant X doesn't apply to X's own TenantAdmin.
   - Otherwise, an Allow from any tenant in the chain allows.
   - Otherwise, the answer is no.
4. Results are cached per user, tenant and key set for the TTL. The cache entry depends on the version of every tenant in the chain, so a change in a parent tenant invalidates it.
5. Nothing calls this check yet except the tests. GU-91's settings authorizer will be the first caller.

### Requirement 5: Explaining the effective permission (103a, D10)

1. `GET /api/members/{userId}/permissions` returns, for a member of the current tenant, one row per catalogue permission (System-only keys left out). It is paged with `FilterParams`:
   - `key`, `name`, `module`.
   - `effect`: Allowed, Denied or NotGranted.
   - `reason`: SuperAdmin, TenantAdmin, Policy or None.
   - `sources`: each grant behind the answer, as tenant, role, policy and effect (Allow or Deny).
2. Field map: sort `key`, `name`, `module` and `effect`; filter `module` and `effect`; search key and name. Default order is module, then key.
3. An optional `tenantId` explains the hierarchy check of Requirement 4 for that tenant instead of the current tenant. The sources then name the tenant each grant comes from. The tenant must be the current tenant or one of its descendants; any other tenant is 404.
4. It needs `auth.members.read` and `auth.permissions.read`. A user who isn't a member is 404. Without a current tenant it returns TENANT_REQUIRED.
5. The same evaluation code answers both the check and the explanation, so they can't disagree.

### Requirement 6: Web (103b)

1. Policy editor: each permission in **In this policy** has an Allow/Deny switch, and denied rows show a red **Deny** chip. Adding a permission adds it as Allow. Unsaved effect changes are marked like other unsaved changes. Save sends `permissionKeys` and `deniedPermissionKeys`.
2. The policies list shows the number of denied keys next to the number of allowed keys.
3. `can()` honours `deniedPermissions` (D9).
4. Members page: each member gets **Permissions**, which opens `/members/$userId/permissions`. That page is a table over Requirement 5 (filterable, sortable, pageable) showing the effect as a chip and the reason with its sources ("Denied by policy *No settings* through role *Auditor*"). It is read-only.
5. Refusals go through ErrorPanel. There are no new error codes beyond those listed here.

### Requirement 7: Tests and docs

1. Unit tests:
   - Evaluation: Allow, Deny, implicit no, Deny across policies and across roles, the SuperAdmin and TenantAdmin rules, the hierarchy (inherit, a child Deny, a parent Deny over a child Allow, a cycle).
   - The hold guard with effects, the DTO validation (a key in both lists), and the cache with effects.
2. Integration tests:
   - The migration default (existing links stay Allow).
   - `PUT` with both lists, effect changes, and the hold guard through the API.
   - A denied member gets 403 `PERMISSION_REQUIRED`.
   - `/auth/me` shows denied keys.
   - The hierarchy check across real tenants.
   - The explanation endpoint: fields, permissions, 404, `tenantId`.
   - Requirement 8: the hold checks on each action that lifts a Deny, Allow-only checks when attaching or granting, and `GET /api/members/{userId}`.
3. Query-count integration tests (D13). They count database commands and don't time them. The data is about 1,000 tenants with chains 5 deep, plus a child tenant with many siblings.
   - A current-tenant check uses a fixed number of queries on a miss, and only the SuperAdmin check on a hit (not cached, as today).
   - A hierarchy check at depth 5 uses no more than 2 queries on a miss (chain and grants), plus the SuperAdmin check every path makes. The count is the same at depth 1.
   - The explanation endpoint uses a fixed number of queries per page, whatever the catalogue size.
4. Web tests: the API functions, `can()` with denied keys, the working set with effects, and the explanation page's URL state.
5. Docs:
   - ARCHITECTURE.md: the evaluation rules, the hierarchy check, and the reason for D4 and D5.
   - ARCHITECTURE.md: the cost model (depth, not count) and the limit on several instances (D14, until GroundUp.Caching).
   - TESTING.md: Part 6 (deny a permission, check the explanation, then remove the Deny).
   - The API guide: the policy permissions body and the explanation endpoint.

### Requirement 8: Gap analysis fixes (103a, 103b)

1. Attaching a policy to a role (`RoleService`) and granting a role to a member (`RoleGrantPolicy`) check only the Allow keys. A Deny is a restriction and needs no hold.
2. Every change that can lift a Deny checks that the caller holds the denied keys, as D7 does. The check is conservative: it covers every key denied by what is removed, even if another policy still denies it.
   - Detaching a policy from a role: the keys the policy denies.
   - Removing a role from a member: the keys the role denies.
   - Deleting a role: the keys the role denies, when the role has members.
   - Removing a member from the tenant: the keys their roles in the tenant deny.

   A refusal is 403 `PERMISSION_NOT_HELD` and names the keys. A TenantAdmin and SuperAdmin hold everything, so only other managers are limited.
3. `GET /api/members/{userId}` returns one member of the current tenant as `TenantMemberDto` (the members list row). It needs `auth.members.read`. Someone who isn't a member is 404. The explanation page uses it for its header, and shows a banner for a Pending member ("Roles have no effect until the invitation is accepted").
4. The role page shows "N allowed · M denied" for each attached policy (103b).
