# Design: Explicit Deny in Policies (GU-103)

Requirements: `requirements.md` (D1 to D14). PRs: **103a** backend (tasks 1 to 3), **103b** web (tasks 4 and 5).

## Overview

```
UserRole ─▶ Role ─▶ RolePolicy ─▶ Policy ─▶ PolicyPermission (Effect) ─▶ Permission
   │ held through an Active membership
   ▼
IUserRoleRepository.GetGrantsAsync(userId, tenantIds)      one query, any number of tenants
   │  rows: tenant, role, policy, key, effect (a role without policies gives a row with no key)
   ▼
PermissionEvaluator (pure)                                  one rule for checks and explanations
   │  input: grants, chain, SuperAdmin flag
   ▼
PermissionService  ── current tenant: chain = [current]     HasPermissionAsync, summary, /auth/me
                   ── given tenant:   chain = T + parents   HasPermissionForTenantAsync (settings, GU-91)
                   ── explanation:    per key, with sources GET /api/members/{userId}/permissions
```

## 1. Data (103a)

- `PermissionEffect` enum in `GroundUp.Auth.Core/Enums`: `Allow = 0`, `Deny = 1`.
- `PolicyPermission.Effect` (default `Allow`). `PolicyPermissionConfiguration`: `.Property(p => p.Effect).IsRequired()`, stored as an int.
- Migration `AddPolicyPermissionEffect` in `GroundUp.Auth.Data.Postgres`: an `integer NOT NULL DEFAULT 0` column. Every existing row becomes Allow. The unique index `(PolicyId, PermissionId)` stays (D6).
- `DefaultSystemRoleSeeder` doesn't change, because new links default to Allow.

## 2. Reading grants (103a)

**`IUserRoleRepository.GetGrantsAsync(Guid userId, IReadOnlyCollection<Guid> tenantIds)`** returns `List<PermissionGrantDto>`. It is a SYSTEM BYPASS with explicit tenants, like `GetByUserIdForTenantAsync`, and runs as one LINQ query:

```
UserRole ur  (ur.UserId == userId && tenantIds.Contains(ur.TenantId), HeldThroughActiveMembership,
              the tenant not soft-deleted)
  join Role r (r.TenantId == ur.TenantId)
  left join RolePolicy → Policy p (p.TenantId == ur.TenantId) → PolicyPermission pp → Permission k
select (ur.TenantId, r.Id, r.Name, p.Id?, p.Name?, k.Key?, pp.Effect?)
```

```csharp
public sealed record PermissionGrantDto(
    Guid TenantId, Guid RoleId, string RoleName,
    Guid? PolicyId, string? PolicyName, string? PermissionKey, PermissionEffect? Effect);
```

- A role with no policies still gives one row with no key. That is enough to see that the user is TenantAdmin there.
- The `TenantId` checks on role and policy keep the old behaviour, where links across tenants in hand-edited data are ignored.
- System roles live in the System tenant, so they contribute only when that tenant is in the chain. That is the same as today: outside the System tenant, a system role's policies resolve to nothing.
- This replaces the N+1 loop in `ResolvePermissionsForRolesAsync` (R3.4).

**`ITenantAncestryQuery.GetChainAsync(Guid tenantId)`** returns `List<Guid>`: the tenant first, then its parents, top last.
- The interface is in `GroundUp.Auth.Data.Abstractions`.
- The implementation is in `GroundUp.Auth.Data.Postgres`, because it uses a recursive CTE (provider-specific SQL stays in Data.Postgres):

```sql
WITH RECURSIVE chain AS (
  SELECT "Id", "ParentTenantId", 0 AS depth FROM "AuthTenants" WHERE "Id" = @id
  UNION ALL
  SELECT t."Id", t."ParentTenantId", c.depth + 1
  FROM "AuthTenants" t JOIN chain c ON t."Id" = c."ParentTenantId"
  WHERE c.depth < 32
)
SELECT "Id", depth FROM chain ORDER BY depth;
```

- Soft-deleted tenants are kept in the chain. The structure doesn't change; only their grants are ignored, through the grants query.
- At depth 32 the walk stops. `PermissionService` treats a chain whose last tenant still has a parent as broken: the answer is no, with a warning logged (R4.2). The CTE can't loop forever because of the depth limit.
- An unknown tenant gives an empty list.

## 3. Evaluation (103a)

`PermissionEvaluator` is a static, pure class in `GroundUp.Auth.Services/Permissions`:

```csharp
internal static EffectivePermissions Evaluate(IReadOnlyList<Guid> chain, IReadOnlyList<PermissionGrantDto> grants);

internal sealed record EffectivePermissions(
    bool AllowAll,                         // TenantAdmin somewhere in the chain
    IReadOnlySet<string> Allowed,          // explicit Allows, minus Denied
    IReadOnlySet<string> Denied,           // Denies that apply (not from a tenant where the user is TenantAdmin)
    IReadOnlyList<PermissionGrantDto> Grants);

internal static bool Holds(EffectivePermissions p, string key)
    => !p.Denied.Contains(key) && (p.AllowAll || p.Allowed.Contains(key));
```

Rules (D2, D3, D5):
- `adminTenants` are the tenants in the chain where the user holds the role named `TenantAdmin`.
- `Denied` holds every Deny grant whose tenant isn't in `adminTenants`. This means that:
  - A Deny in Acme West restricts Acme's admin.
  - A Deny in Acme restricts Acme West's admin (a parent Deny wins).
  - A Deny in T doesn't restrict T's own admin.
- `Allowed` holds every Allow grant whose key isn't denied.
- `AllowAll` is true when `adminTenants` isn't empty.
- SuperAdmin is checked before evaluation and is always allowed (D4). It is never cached as a set, as today.

For the current tenant the chain is `[current]`. The rule then reduces to today's behaviour plus denies:
- The current tenant's TenantAdmin gets `AllowAll`, and no deny applies in their own tenant.
- Anyone else needs an Allow and no Deny.

## 4. PermissionService (103a)

Today's methods keep their signatures and use the evaluator with `[current]`:
- `GetUserPermissionsAsync` keeps its signature and returns `Allowed`, so it never contains a denied key.
- `HasPermissionAsync` and `HasAnyPermissionAsync` run the SuperAdmin check, then `Holds` on the cached `EffectivePermissions`.
  - The separate TenantAdmin query goes away. The grants rows show it, so a miss costs one query instead of two or more.
- `GetPermissionSummaryAsync` works as follows:
  - SuperAdmin: `(true, [], [])`.
  - No tenant: `(false, [], [])`.
  - `AllowAll` (TenantAdmin of the current tenant): `(true, [], [])`.
  - Anyone else: `(false, Allowed sorted, Denied sorted)`.
  - `PermissionSummaryDto` gains `List<string> DeniedPermissions`. It is added last, so existing positional constructions get a default.

New methods on `IPermissionService`:

```csharp
Task<bool> HasPermissionForTenantAsync(Guid userId, string permissionKey, Guid tenantId, CancellationToken ct = default);
Task<EffectivePermissionsDto> GetEffectivePermissionsAsync(Guid userId, Guid tenantId, CancellationToken ct = default); // used by the explanation
```

`HasPermissionForTenantAsync` works in five steps:
1. Check SuperAdmin.
2. Get the chain from the cache, or from `GetChainAsync`.
3. Return false if the chain is broken.
4. Get `EffectivePermissions` for (user, chain) from the cache, or from `GetGrantsAsync(user, chain)` and then `Evaluate`.
5. Apply `Holds`.

**Cache (R3.3, R4.4):**

| Entry | Key | Holds | Valid while |
|---|---|---|---|
| Current tenant | `permissions:{userId}:{tenantId}` (as today) | `CachedPermissions(Versions, EffectivePermissions)` | the tenant's version and the user's version are unchanged; TTL |
| Hierarchy | `permissions:chain:{userId}:{tenantId}` | the same record, with one version per chain tenant | every chain tenant's version and the user's version are unchanged; TTL |
| Chain | `tenant-chain:{tenantId}` | `List<Guid>` | 6 hours absolute (`ParentTenantId` is immutable) |

- `PermissionCacheVersions` gains a per-user version: `CurrentUser(userId)` and `BumpUser(userId)`. Today a role change evicts only `permissions:{user}:{tenant}` (`UserRoleChangedHandler`, `TenantAccessRevoker.EvictPermissions`). That would leave chain entries below the tenant stale. Both places also call `BumpUser`, so every entry for that user reloads.
- Versions are read before loading, as today (GU-96), so a change saved during a load makes the new entry stale at once.
- The cache stays per process (D14).

## 5. Policies: writing effects (103a)

- `SetPolicyPermissionsDto(List<string> PermissionKeys, List<string>? DeniedPermissionKeys = null)`. `CreatePolicyDto` gains `DeniedPermissionKeys` the same way.
- The validator refuses a key in both lists ("The permission 'x' cannot be both allowed and denied.") with 400, and applies the existing key-list rules to both lists.
- `ResolveKeysAsync` runs over the union of both lists, so unknown and System-only keys are refused in either.
- `PolicyRepository.ReplacePermissionsAsync(policyId, IReadOnlyDictionary<Guid, PermissionEffect> target)`:
  - It removes links that are not in the target and adds the missing ones.
  - It updates `Effect` in place when the effect differs.
  - It returns `PolicyPermissionChangesDto(Added, Removed, Changed)`. `HasChanges` includes `Changed`.
- `PolicyPermissionDto` gains `Effect`.
- `PolicyService.SetPermissionsAsync` and `CreateAsync` check holds on (D7, R2.4):
  - Allow keys that are new to the policy.
  - Keys that were Deny and are now Allow or gone.
- Events: the existing created and deleted events, plus `EntityUpdatedEvent<PolicyPermissionDto>` for `Changed`. The cache bump is as today.
- Reads:
  - `PolicyDetailDto.Permissions` becomes `List<PolicyPermissionEntryDto>`: the `PermissionDto` fields plus `Effect`. The JSON stays the same with an added `effect`.
  - `TenantPolicyDto` gains `DeniedPermissionKeys`, and `PermissionKeys` lists only Allow keys.
  - The list query projects both lists.
  - A new sort field `deniedCount` is added.
- `PermissionHoldGuard` uses the summary, which now leaves denied keys out of `Permissions`, so a denied key counts as not held (R3.6) with no code change. A test covers it.

## 5b. Hold checks elsewhere (103a, R8.1 and R8.2)

The existing callers of `PermissionHoldGuard`:
- `RoleService.AttachPolicyAsync` checks `policy.Permissions.Where(Effect == Allow)`.
- `RoleGrantPolicy.CheckCallerHoldsRolePermissionsAsync` checks `GetPermissionGrantsAsync(roleId)`. That method gains `Effect`, and the check filters to Allow.

New checks, through `PermissionHoldGuard.CheckCanLiftDeniesAsync(callerId, deniedKeys)` (a second method on the existing guard rather than a new class, so no constructor changes), with the message "You cannot remove a restriction on permissions you do not hold.":

| Action | Code | Denied keys |
|---|---|---|
| Detach a policy | `RoleService.DetachPolicyAsync` | the policy's Deny keys |
| Remove a role from a member | `RoleGrantPolicy` (remove), used by `IUserRoleService` | the role's Deny keys (`GetPermissionGrantsAsync`) |
| Remove a member | `MemberManagementService.RemoveMemberAsync`, which runs `RoleGrantPolicy` (remove) for each role and passes `PERMISSION_NOT_HELD` through | the Deny keys of each role |
| Delete a role | none needed | a role with holders is already refused (409 `ROLE_IN_USE`), so no Deny is lifted |

As before, TenantAdmins and SuperAdmins pass; the guard limits managers acting through `auth.roles.assign` or `auth.roles.write`.

`GET /api/roles/{id}/permissions` lists each key with `grantedBy` (Allow) and the new `deniedBy` (Deny), so the role page does not show a denied key as granted.

## 5c. One member (103a, R8.3)

- `IMemberManagementService.GetMemberAsync(Guid userId)` has `[RequiresPermission(auth.members.read)]` and returns `TenantMemberDto`. It reuses the members list projection, filtered to one user.
- `MembersController`: `GET /api/members/{userId}`.
- Without a current tenant it returns TENANT_REQUIRED. Someone who isn't a member is 404.

## 6. Explanation endpoint (103a)

- `IMemberManagementService.GetEffectivePermissionsAsync(Guid userId, FilterParams filter, Guid? tenantId)` has `[RequiresPermission(auth.members.read, auth.permissions.read)]`. The service is already wrapped by the authorization proxy.
- `MembersController`: `GET /api/members/{userId}/permissions?tenantId=…`, plus the usual paging headers.

Flow (fixed query count):
1. No current tenant: TENANT_REQUIRED.
2. The user is not a member of the current tenant (any status): 404.
3. Find the target tenant: `tenantId ?? current`. Get its chain from the cache or one query. If the chain doesn't contain the current tenant, return 404 (R5.3: only the current tenant or its descendants).
4. `EffectivePermissions`: one grants query for the chain. It isn't cached, so the view is always fresh. The user's SuperAdmin flag is one query.
5. The catalogue: every non-System-only permission, in one query.
6. Build one row per permission, then filter, sort and page in memory. The catalogue is hundreds or thousands of keys, and paging in memory keeps a fixed number of queries per page.

```csharp
public sealed record EffectivePermissionDto(
    string Key, string Name, string Module,
    EffectiveDecision Effect,                    // Allowed, Denied, NotGranted
    EffectiveReason Reason,                      // SuperAdmin, TenantAdmin, Policy, None
    List<PermissionSourceDto> Sources);

public sealed record PermissionSourceDto(
    Guid TenantId, string TenantName, Guid RoleId, string RoleName,
    Guid? PolicyId, string? PolicyName, PermissionEffect? Effect,     // a TenantAdmin source has no policy
    bool Applies);                                                     // false: a Deny ignored because the user is TenantAdmin there
```

Enums are serialized as numbers like the rest of the API: `effect` Allowed 0, Denied 1, NotGranted 2; `reason` SuperAdmin 0, TenantAdmin 1, Policy 2, None 3. `filters[effect]` accepts the name or the number. The service layer cannot use the repository list pipeline, so the rows are filtered, sorted and paged by `EffectivePermissionRows` in memory.

How each row is decided:
- SuperAdmin: Allowed, reason SuperAdmin, no sources.
- A key in `Denied`: Denied, reason Policy. The sources are the Deny grants that apply.
- `AllowAll`: Allowed, reason TenantAdmin. The source is the TenantAdmin role or roles. Explicit Allow grants are listed too.
- A key in `Allowed`: Allowed, reason Policy. The sources are the Allow grants.
- Otherwise: NotGranted, reason None. Deny grants that don't apply, because the user is admin in that tenant, are still listed as sources, so the user can see why they don't count.
- Tenant names come from one query over the chain's tenants.

Field map: sort `key`, `name`, `module` and `effect`; filter `module` and `effect`; search key and name. Default order is module, then key.

`GetEffectivePermissionsAsync` on `IPermissionService` (section 4) does steps 3 and 4. The member service does the rest. Checks and explanations share `Evaluate`, so they can't disagree (R5.5).

## 7. Web (103b)

- **`api/policies.ts`:**
  - Types gain `effect` and `deniedPermissionKeys`.
  - `setPolicyPermissions(policyId, permissionKeys, deniedPermissionKeys)`.
  - `getMemberPermissions(userId, view, tenantId?)`.
- **`features/access/permissions.ts`:** `can(me, key)` returns `!(me.deniedPermissions ?? []).includes(key) && (me.allPermissions === true || (me.permissions ?? []).includes(key))`.
- **`features/policies/workingSet.ts`:**
  - `saved` becomes a `ReadonlyMap<string, Effect>`. `added` is a `Map` (new keys start as Allow).
  - `removed` stays a `Set`. There is a new `effectChanges: Map<string, Effect>`.
  - New `setEffect(ws, key, effect)`. Setting a saved key back to its saved effect drops the change.
  - `isDirty`, `changes` and `workingRows` cover effects. A row gains `effect` and `effectChanged`.
  - `toRequest(ws)` returns `{ permissionKeys, deniedPermissionKeys }`.
- **`PolicyEditorPage`:**
  - Each row in **In this policy** gets a small Allow/Deny toggle (MUI `ToggleButtonGroup`, size small).
  - A denied row shows a red **Deny** chip.
  - An unsaved effect change is marked **changed**, like **new**.
  - The page is read-only without `auth.permissions.write`.
- **`PoliciesPage`:** the column "Permissions" shows "12 allowed · 2 denied".
- **`RoleDetailPage`:** each attached policy shows "N allowed · M denied". The counts come from the policies the page already loads (`TenantPolicyDto`).
- **Members page:**
  - A **Permissions** row action opens the new route `routes/members.$userId.permissions.tsx`, which shows `MemberPermissionsPage`.
  - The header shows the member's name, email and status from `GET /api/members/{userId}`, with ‹ Members (the list's view is kept). A Pending member gets a banner: "Roles have no effect until the invitation is accepted."
  - Below it is a `ListTable`:
    - Columns: permission, module, effect chip (Allowed green, Denied red, Not granted grey), and why.
    - "Why" is one line per source, for example "Denied by policy *No settings* (role *Auditor*, Acme West)" or "TenantAdmin of Acme".
    - Search, module and effect filters, sorting and paging, with URL state.
  - The page needs `auth.members.read` and `auth.permissions.read` (`RequirePermission`).
- Refusals go through ErrorPanel.

## 8. Tests

**Unit:**
- `PermissionEvaluatorTests`:
  - Allow, Deny, and implicit no.
  - Deny across policies and across roles.
  - The TenantAdmin rules: an own-tenant Deny is ignored; a child Deny restricts the parent's admin; a parent Deny restricts the child's admin.
  - Inherit from the parent, a broken chain, and a role without policies.
- `PermissionService` tests: the current-tenant path with effects, the summary with denied keys, the cache (tenant and user versions, chain entries), and the SuperAdmin short-circuit for the hierarchy check.
- The policy validator (a key in both lists) and the hold guard with effects (D7 cases).
- `ReplacePermissionsAsync` change detection.

**Integration:**
- Migration: links that existed before are Allow. The migration is tested on a fresh database, then a seeded link is checked for Allow.
- `PUT /api/policies/{id}/permissions` with both lists, an effect change, a key in both lists (400), and the hold guard (`PERMISSION_NOT_HELD` when removing a Deny on a key the caller doesn't hold).
- A denied member gets 403 `PERMISSION_REQUIRED` on an attributed endpoint. A TenantAdmin with the same Deny passes.
- `/auth/me` returns `deniedPermissions`.
- The hierarchy check on real tenants: Acme → Acme West → child, covering inherit, a child Deny and a parent Deny.
- The explanation endpoint: fields, sources, the permissions it needs, 404 (not a member, or a tenant outside the subtree), `tenantId`.

**Query counts (R7.3):**
- A test-only `CountingCommandInterceptor : DbCommandInterceptor` counts commands per scope. A dedicated fixture and collection add it to `AuthDbContext`, and seed 1,000 tenants plus a chain 5 deep, so other collections aren't affected.
- The tests assert:
  - A current-tenant miss uses 2 queries (SuperAdmin and grants). A hit uses 1, the SuperAdmin check, which isn't cached, as today.
  - A hierarchy miss uses at most 3 at depth 5 and the same at depth 1 (SuperAdmin, chain, grants). With the chain cached it uses 2.
  - An explanation page uses a fixed count for 20 and for 500 catalogue keys.

**Web:** `can()` with denied keys; the working set (`setEffect`, back to saved, `toRequest`, dirty); the API body; the explanation page's URL state.

## 9. Docs

- **ARCHITECTURE.md:**
  - The permission evaluation section: effects, the AWS rule, D4 and D5 with their reasons, and the hierarchy check.
  - The cost model: it depends on depth, not on count.
  - The cache on several instances (D14) and the user version.
- **TESTING.md Part 6:** Alice denies `auth.invitations.write` for role *Member*. Bob (Member) is then refused. The explanation page shows "Denied by policy …". Then remove the Deny.
- **The API guide:** the policy permissions body (`deniedPermissionKeys`), the explanation endpoint, and the `/auth/me` field.

## Risks and choices

| Item | Choice |
|---|---|
| The TenantAdmin query goes away from the current-tenant check | The grants rows contain it. One query fewer per miss. Covered by the existing TenantAdmin tests. |
| SuperAdmin check is a query on every call, as today | Unchanged in this story. It could be cached per user version later. |
| A deny someone can't see | The explanation page lists every applying Deny with tenant, role and policy (D10). |
| A Deny that locks a tenant out | It can't happen in the tenant itself (D5), and SuperAdmin is never restricted (D4). A parent's Deny over a child's admin is intended (D3), and the parent's admin can remove it. |
| Recursive CTE | Provider-specific, so it lives in `GroundUp.Auth.Data.Postgres` behind `ITenantAncestryQuery`. |
| A soft-deleted tenant in the middle of a chain | It stays in the chain, and its grants are ignored. |
