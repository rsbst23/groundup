# Design: Scoped Access (GU-105)

Implements [requirements.md](requirements.md) and the model in [model.md](model.md). Working names from the requirements are fixed here.

## 1. Overview

```
GroundUp.Core            ScopeLevel entity, ScopeRef, ScopeIds, IScopeHierarchy, IScopeLevelRegistry,
                         IScopeChainService, ICurrentScope, ScopeChain
GroundUp.Data.Abstractions  IScopeLevelRepository
GroundUp.Repositories    ScopeLevelRepository (over GroundUpDbContext)
GroundUp.Data.Postgres   ScopeLevelConfiguration (table ScopeLevels, app database)
GroundUp.Services        ScopeLevelRegistry, ScopeChainService, ScopeLevelSeeder, SystemScopeHierarchy,
                         DefaultCurrentScope, AddGroundUpScopes(...)
GroundUp.Auth.*          TenantScopeHierarchy, JwtCurrentScope, Membership, scoped Role/Policy/UserRole,
                         PermissionService at a scope, set-scope, LevelAdminSeeder
Sample                   Workspace level over the Workspace entity (WorkspaceScopeHierarchy; was Project), first admin on create
```

**Rule: access is scope-based, isolation is tenant-based** (model §9a). Every access table, check, event and cache key uses a scope (`LevelId`, `ScopeId`) and never `TenantId`. Tenant stays the named isolation level: `ITenantEntity`, `BaseTenantRepository`, `ITenantContext`, `tid`, host resolution, realms, invitations, join links, the default role, rate limits and `IEvent.TenantId` keep `TenantId`. A tenant's scope id is its tenant id.

Dependency rules stay as they are: Core has no GroundUp references; auth reaches levels through Core interfaces implemented in `GroundUp.Services` (which `GroundUp.Auth.Services` already references).

## 2. Levels (105a)

### 2.1 Entity

`GroundUp.Core/Entities/Scopes/ScopeLevel.cs` replaces `SettingLevel`:

```csharp
public sealed class ScopeLevel : BaseEntity, IAuditable
{
    public required string Key { get; set; }          // "system", "tenant", "workspace"; unique, lower case
    public required string Name { get; set; }         // "System", "Tenant", "Workspace"
    public string? Description { get; set; }
    public Guid? ParentLevelId { get; set; }          // null only for System
    public ScopeLevel? ParentLevel { get; set; }
    public bool InheritsRoles { get; set; }
    public bool AllowsNesting { get; set; }           // a scope's parent may be of the same level (Tenant)
    public int DisplayOrder { get; set; }
    // IAuditable fields
}
```

- Table `ScopeLevels` in the app's database (`GroundUpDbContext` applies the configuration, as it does for settings today). Unique index on `Key`. `ParentLevelId` self-FK, `Restrict`.
- Ids are UUID v7, created on first sync. Auth stores level ids without a foreign key (separate context, same database), as the sample's `Workspace.TenantId` does.
- Settings tables keep their FKs, now to `ScopeLevels` (`SettingDefinitionLevel.LevelId`, `SettingValue.LevelId`).

### 2.2 Registration and sync

```csharp
services.AddGroundUpScopes(levels => levels
    .AddLevel("workspace", "Workspace", parent: "tenant", inheritsRoles: false)
    .WithHierarchy<WorkspaceScopeHierarchy>());
```

- `AddGroundUpScopes` always registers **System** (`system`, one scope, built-in hierarchy). It registers **Tenant** (`tenant`, parent `system`, `InheritsRoles = true`, `AllowsNesting = true`) unless `levels.WithoutTenantLevel()` is called (D3: apps without multi-tenancy).
- Without the auth module the Tenant level uses `FlatTenantHierarchy`: any non-empty id exists, its parent is System, no children. This keeps settings working with `ITenantContext` as today (Requirement 1.6). `AddGroundUpAuth` replaces it with `TenantScopeHierarchy`.
- `AddGroundUpSettings` calls `AddGroundUpScopes()` with defaults when the app has not (idempotent, `TryAdd`).
- Registrations are validated at startup: unique keys, exactly one root, parents registered, no cycles, a hierarchy for every level. A failure stops the app with a clear message.
- **`ScopeLevelSeeder`** (`IDataSeeder`, `Order = 1`, before the settings seeders at 5) syncs registrations to the table: insert missing levels; update `Name`, `ParentLevelId`, `InheritsRoles`, `AllowsNesting`, `DisplayOrder` when they differ; a table row with no registration is left alone and logged as a warning. `DefaultSettingLevelSeeder` is removed.
- **`IScopeLevelRegistry`** (singleton): `GetAsync(string key)`, `GetAsync(Guid levelId)`, `GetAllAsync()`, returning `ScopeLevelInfo(Id, Key, Name, ParentLevelId, InheritsRoles, AllowsNesting, DisplayOrder)`. It loads the table once (lazily, through a scoped `IScopeLevelRepository`) and caches it; the seeder refreshes it after a sync. Lazy loading matters for integration fixtures, which do not run seeders: they call a test helper that runs `ScopeLevelSeeder` once.
- Well-known keys: `ScopeLevelKeys.System = "system"`, `ScopeLevelKeys.Tenant = "tenant"` (Core).

### 2.3 Replacing name lookups

| Today | Becomes |
|---|---|
| `ISettingsRepository.GetLevelIdByNameAsync("System"/"Tenant")` | `IScopeLevelRegistry.GetAsync(ScopeLevelKeys.System / Tenant)` |
| `DefaultScopeChainProvider` (Tenant, System by name) | built from `ICurrentScope` and `IScopeChainService` (§3.4) |
| `SettingsAuthorizer.IsLevel(levelName, "System"/"Tenant")` | compares level keys |
| `SessionPolicyProvider.GetLevelIdsAsync` (names) | registry by key |
| `SessionPolicyWriteValidator` (`LevelName`) | `SettingWriteContext.LevelKey` |
| `SetupWizardService.GetSystemLevelIdAsync` | registry |
| `EnsureSettingDefinitionRequest.AllowedLevelNames` | `AllowedLevelKeys` |

`SettingWriteContext(Key, Value, LevelId, LevelName, ScopeId)` becomes `(Key, Value, LevelId, LevelKey, ScopeId)`; `ISettingsAuthorizer` takes the key too.

The sample's `SettingLevelsController` keeps `GET` only (list, get); create, update and delete go, with their DTOs, validators and `ISettingsAdminService` methods (D13).

## 3. Scopes, hierarchy and chain (105a)

### 3.1 Types (Core)

```csharp
public readonly record struct ScopeRef(Guid LevelId, Guid ScopeId);

public static class ScopeIds
{
    public static readonly Guid System = new("00000000-0000-0000-0000-000000000001"); // the one System scope
}

public sealed record ScopeNode(ScopeRef Scope, string LevelKey, string Name, ScopeRef? Parent);

public sealed record ScopeChain(IReadOnlyList<ScopeNode> Nodes, bool IsComplete); // most specific first, ends at System
```

`ScopeIds.System` reuses today's `SystemTenantId` value, so the constant reads the same in logs; it no longer names a tenant row.

### 3.2 Hierarchy interface

```csharp
public interface IScopeHierarchy
{
    string LevelKey { get; }
    Task<IReadOnlyList<ScopeNodeInfo>> GetAncestorsAsync(Guid scopeId, CancellationToken ct = default);
    Task<IReadOnlyList<ScopeNodeInfo>> GetNodesAsync(IReadOnlyCollection<Guid> scopeIds, CancellationToken ct = default);
    Task<PaginatedData<ScopeNodeInfo>> GetChildrenAsync(string parentLevelKey, Guid parentScopeId, FilterParams filter, CancellationToken ct = default);
}

public sealed record ScopeNodeInfo(Guid ScopeId, string Name, string? ParentLevelKey, Guid? ParentScopeId);
```

- Hierarchies work with level keys, not ids (`ScopeNodeInfo`); the chain service maps keys to ids.
- `GetAncestorsAsync` returns the scope and its ancestors at the same level in one read (a tenant and its parent tenants: one recursive query); for a level that does not nest, the scope alone.
- `GetNodesAsync` returns the nodes that exist (name and parent), one query for many ids.
- `GetChildrenAsync` returns this level's scopes whose parent is the given scope (search by name, sort by name, paging). The children endpoint asks each child level's hierarchy.
- Registered with `services.AddScopeHierarchy<T>()` (scoped). The stand-in `FlatTenantHierarchy` never wins over another Tenant hierarchy; otherwise the last registration for a key wins. `ScopeHierarchyStartupCheck` stops the application when a registered level has no hierarchy.
- Implementations:
  - `SystemScopeHierarchy` (Services): one node, `ScopeIds.System`, name "System", no parent; children: none of its own level.
  - `TenantScopeHierarchy` (Auth.Repositories over `AuthDbContext`): parent is `ParentTenantId` or System; soft-deleted tenants do not exist. Children of System are top-level tenants; children of a tenant are its child tenants.
  - `WorkspaceScopeHierarchy` (sample, over `SampleDbContext`): a workspace's parent is its tenant (`Workspace.TenantId`); children of a tenant are its workspaces.
  - `FlatTenantHierarchy` (Services, no auth module): see §2.2.

### 3.3 Chain service

```csharp
public interface IScopeChainService
{
    Task<ScopeChain?> GetChainAsync(ScopeRef scope, CancellationToken ct = default);
    Task<ScopeNode?> GetOwningTenantAsync(ScopeRef scope, CancellationToken ct = default); // nearest Tenant node
}
```

- Walks up level by level. Each step asks the hierarchy of the current node's parent level for one node; Tenant steps use `ITenantAncestryQuery` (one recursive CTE for the whole tenant part), so a chain Workspace → Tenant → Tenant → System costs **two queries** (workspace, tenant ancestry).
- Each parent must be of the registered parent level, or of the same level when `AllowsNesting`. Otherwise, or past depth 32, or for an unknown scope, the result is `null` and a warning is logged (Requirement 2.3). Callers treat `null` as "no permission" / "not found".
- Cached in `IMemoryCache` under `scope-chain:{levelId}:{scopeId}` for 15 minutes (not 6 hours: chains carry the names users see, so a rename should show soon). Unknown or broken chains are not cached. Writes that change a parent (tenant reparenting, workspace delete) call `IScopeChainService.Evict(scope)`; deleting a scope also evicts. Chains of scopes below expire with the TTL, as does a stale chain on another instance (Redis later). The GU-103 `tenant-chain:` cache used by the permission check moves onto this service in task 7.

### 3.4 Current scope

```csharp
public interface ICurrentScope
{
    Task<ScopeRef> GetAsync(CancellationToken ct = default);
}
```

- `DefaultCurrentScope` (Services): the current tenant when `ITenantContext.TenantId` is set and a Tenant level exists, else System.
- `JwtCurrentScope` (Auth.Services, replaces the default with `AddGroundUpAuth`): the `scp` claim when present (§6), else the default rule.
- `DefaultScopeChainProvider` (settings) becomes: current scope → `GetChainAsync` → `SettingScopeEntry` list. Settings use the **full chain**, ignoring `InheritsRoles` (model §9).
- `SettingScopeEntry(Guid LevelId, Guid? ScopeId)` becomes `SettingScopeEntry(Guid LevelId, Guid ScopeId)`; System entries use `ScopeIds.System`. `SessionPolicyProvider` builds `[(tenant, tenantId), (system, ScopeIds.System)]`.

## 4. Auth data model (105b)

### 4.1 Tables

| Entity (table) | Columns after GU-105 | Unique |
|---|---|---|
| `Membership` (`AuthMemberships`, was `UserTenant` / `AuthUserTenants`) | `UserId`, `LevelId`, `ScopeId`, `ParentMembershipId?`, `ExternalUserId?`, `Status` | `(UserId, LevelId, ScopeId)` |
| `Role` (`AuthRoles`) | `OwnerLevelId`, `OwnerScopeId`, `AssignableLevelId`, `Name`, `Description?`, `IsBuiltIn` | `(OwnerLevelId, OwnerScopeId, lower(Name))` |
| `Policy` (`AuthPolicies`) | `OwnerLevelId`, `OwnerScopeId`, `Name`, `Description?` | `(OwnerLevelId, OwnerScopeId, lower(Name))` |
| `UserRole` (`AuthUserRoles`) | `UserId`, `RoleId`, `LevelId`, `ScopeId`, `Source` | `(UserId, RoleId, LevelId, ScopeId, Source)` |
| `RolePolicy`, `PolicyPermission`, `Permission` | unchanged | unchanged |
| `Tenant` | unchanged; the seeded System tenant row is no longer created | |

- `Role.TenantId`, `Policy.TenantId`, `UserRole.TenantId`, `UserTenant.TenantId` and `RoleType` are dropped. These entities stop being `ITenantEntity`; their repositories become `BaseRepository` with explicit scope filters (§4.3), since every read is "this scope" or "this chain", which a single `TenantId` column cannot express.
- `ParentMembershipId` points at the user's membership at the parent scope (null directly under System). With `Restrict` delete it lets the database refuse an orphan, and the cascade in §5.4 walks it.
- `ExternalUserId` stays on memberships (per-tenant external identity, a pattern to preserve); it is set only on Tenant-level memberships.
- Indexes: `AuthUserRoles (UserId, ScopeId)`, `AuthMemberships (ScopeId, Status)`, `AuthRoles (OwnerScopeId)`, `AuthPolicies (OwnerScopeId)`.
- `Invitation` and `JoinLink` keep `TenantId` (tenant-level only, D14) and their `RoleId`.

### 4.2 Built-in Admin roles

- **One built-in Admin role per level, owned at System**: "System Admin" (assignable at System), "Tenant Admin" (assignable at Tenant), "Workspace Admin" (assignable at Workspace). Name: `{Level.Name} Admin`. `IsBuiltIn = true`.
- `LevelAdminSeeder` (auth, after `ScopeLevelSeeder`) ensures one per registered level. Today's per-tenant `TenantAdmin` rows go away; organization provisioning no longer creates a role.
- Built-in roles cannot be renamed, deleted, made default or given policies (`ROLE_IS_BUILT_IN`), as TenantAdmin today. They have no policies; the evaluator treats them as AllowAll at the scope where assigned (§5.2).
- `AuthRoleNames.SuperAdmin` / `TenantAdmin` become `AuthRoleNames.SystemAdmin = "System Admin"` and a helper `AuthRoleNames.AdminOf(levelName)`. Code identifies built-in admins by `IsBuiltIn` and `AssignableLevelId`, never by name (`RoleKinds` §5.3).
- The `FullAccess` policy goes: System Admin passes every check before the evaluator (D18).

### 4.3 Repositories

- `ScopedQueries` helpers (Auth.Repositories): `OwnedAt(chain)` = `OwnerScopeId IN chain ids` (roles, policies visible at a scope); `AssignedAt(scopes)`; `HeldThroughActiveMembership` becomes "an Active membership at the assignment's own scope".
- `RoleRepository` / `PolicyRepository` list at a scope with `OwnedAt(chain)`, adding `ownerLevelKey`, `ownerScopeId`, `ownerName` and `isInherited` (owned above the current scope). Field maps gain `ownerLevel` (filter) and `assignableLevel` (filter); search and sorts stay.
- `MembershipRepository` (was `UserTenantRepository`): get, list per scope (paged, the member list), add, set status, and `GetSubtreeAsync(userId, membershipId)` (recursive CTE over `ParentMembershipId`) for the cascade.
- `UserRoleRepository.GetGrantsAsync(Guid userId, IReadOnlyCollection<ScopeRef> scopes)` keeps its one-query shape: assignments at the given scopes, held through an Active membership at the same scope, joined to role, role policies and policy permissions. `PermissionGrantDto` gains `LevelId` and `ScopeId` and drops `TenantId`.
- `IsSystemAdminAsync(userId)`: one query, an assignment of the System Admin role at `ScopeIds.System` with an Active System membership. It replaces `GetSystemRolesForUserAsync`.

### 4.4 Migrations and reset

- The sample's settings migrations carry rows over, because the change is mechanical: `ScopeLevels` renames `SettingLevels` (ids kept, keys from names, Tenant flags), and a second migration in task 2 makes `SettingValues.ScopeId` non-null with null System scopes set to `ScopeIds.System`. The new auth migration (`ScopedAccess`, 105b-1) assumes empty tables (D11) and starts with a guard that fails with "run scripts/dev-reset.ps1 first" when the affected tables have rows, so nobody migrates real data by accident.
- `scripts/dev-reset.ps1`: `docker compose down -v` (Postgres and Keycloak volumes), `docker compose up -d`, wait for health, then `dotnet ef database update` for `AuthDbContext` (until GU-104 migrates it at startup). The sample migrates its own context and runs the seeders on start; the setup wizard runs again from the beginning. Keycloak is reset too because the wizard's Keycloak step writes the admin client secret into settings, which the reset deletes. TESTING.md gets a "Resetting the dev environment" section.

### 4.5 The tenant bridge (task 5, agreed with Rob; removed by tasks 6 to 9)

Task 5 changes the tables but keeps every API and service unchanged, so all suites keep passing while the behaviour moves over in tasks 6 to 9:

- The DTOs keep their shapes. `TenantId` on `RoleDto`, `PolicyDto`, `UserRoleDto`, `UserTenantDto` and `PermissionGrantDto` carries the owner scope or the scope (Mapperly maps it); `RoleDto.IsSystem` carries `IsBuiltIn`. `ScopeIds.System` equals the old `SystemTenantId`, so System-level rows read as before.
- `TenantScopedRepository<TEntity, TDto>` (Auth.Repositories) replaces `BaseTenantRepository` for the four entities: the current tenant's rows through a filter on the scope columns, stamping on add, scope columns kept on update. `AuthScopeLevels` supplies the System and Tenant level ids (a scope id is `ScopeIds.System` or a tenant).
- A tenant's roles are the ones it owns plus the built-in Tenant Admin, which reports the current tenant as its `TenantId`. Callbacks without a current tenant use `IRoleRepository.FindByIdAnyTenantAsync(roleId, tenantId)`. A tenant cannot update or delete the built-in role (write filter), and `RoleService` refuses any change to a built-in role, including its description, with `ROLE_IS_BUILT_IN`, because every tenant shares it.
- The grant query accepts a role owned at the assignment's tenant or a built-in one; the evaluator still finds TenantAdmin by name (task 7 moves it to the flag).
- The built-in Admins keep the names `SuperAdmin` and `TenantAdmin` until task 7.4 renames them (and every check moves to `IsBuiltIn` and the assignable level); `LevelAdminSeeder` renames the rows when the names change. Other levels get `{Name} Admin`.
- `Role.RoleType` stays until the web console moves to assignable levels (105c): the create dialog still offers Application or Workspace.
- `ParentMembershipId` stays null until task 9.
- Task 6 adds the scope-aware repository methods next to the bridge ones (`ListAtAsync` / `GetAtAsync` for roles and policies, `IMembershipRepository`, `GetScopedGrantsAsync`, `IsSystemAdminAsync`, `GetHolderIdsAtAsync`); services move to them in tasks 7 to 9, which delete the bridge. A role assignable only at a level above the scope (the System Admin seen from a tenant, a Tenant role seen from a workspace) is not listed at that scope.
- The setup wizard checks the System level (`HasSystemLevelAsync`) instead of the System tenant.

## 5. Permissions (105b)

### 5.1 Counted scopes

```
Counted(S): chain = GetChainAsync(S); result = [S]
            for node in chain after S: if level(previous node).InheritsRoles: add node else stop
```

Examples (Tenant inherits, Workspace does not):
- Acme West → [Acme West, Acme, System].
- Case 1042 → [Case 1042].
- System → [System].

### 5.2 The check

```csharp
Task<bool> HasPermissionAtScopeAsync(Guid userId, string key, ScopeRef scope, CancellationToken ct = default);
Task<EffectivePermissionsReport> GetEffectivePermissionsAsync(Guid userId, ScopeRef scope, CancellationToken ct = default);
```

1. Empty user, or no chain: false.
2. `IsSystemAdminAsync(userId)`: true (D18), before the cache, as SuperAdmin today.
3. `GetGrantsAsync(userId, Counted(S))`, cached (§5.5), then `PermissionEvaluator.Evaluate`.

`PermissionEvaluator` keeps its rules with "tenant" read as "scope":
- `adminScopes` = scopes where the user holds a built-in Admin role (by `IsBuiltIn`, not name).
- A Deny counts unless its grant's scope is in `adminScopes` (GU-103 D5: a Deny at S does not restrict S's own Admins; it restricts an Admin from above).
- `AllowAll = adminScopes.Count > 0`.
- `Holds(key) = !Denied(key) && (AllowAll || Allowed(key))`.

Other members:
- `HasPermissionAsync(userId, key)` = at `ICurrentScope`. The interceptor is unchanged and so checks the current scope (Requirement 5.4, 5.5).
- `HasPermissionForTenantAsync` is removed; its callers use `HasPermissionAtScopeAsync` with the tenant's `ScopeRef`.
- `GetPermissionSummaryAsync` (feeds `/auth/me`) at the current scope.
- `HasSystemRoleAsync` / `HasAnySystemRoleAsync` become `IsSystemAdminAsync`. `[RequiresRole(SuperAdmin)]` becomes `[RequiresSystemAdmin]` (the interceptor calls `IsSystemAdminAsync`).
- The effective-permissions report lists each grant with level key, scope id and name, role and policy, and marks Denies that do not apply (Admin at that scope), as GU-103's report does.

### 5.3 Granting

`RoleKinds.Classify(role)`: `SystemAdmin` (built-in, assignable at System), `LevelAdmin` (built-in, other levels), `Other`.

`RoleGrantPolicy.CheckAsync(caller, target, role, scope S, change)`:
1. The role is assignable at S: `role.AssignableLevelId == S.LevelId`, and the role's owner scope is in S's chain. Otherwise 400.
2. On assign, the target has an Active membership at S, else **409 `NOT_A_MEMBER`**.
3. Who may:
   - `SystemAdmin` role: a System Admin only.
   - `LevelAdmin` role: a System Admin, or a holder of a built-in Admin role at a scope in S's chain (S or any ancestor, whatever the inherit flags).
   - `Other`: as above, or a holder of `auth.roles.assign` at S (which counts the roles S inherits), or at an ancestor A where the caller also holds `auth.scopes.manage-below` (agreed with Rob in task 9: a right held above counts below only when a role says so; built-in Admins hold every key). Checked with `HasPermissionAtScopeAsync` from S upward, stopping at the first hit (`ScopeRightFinder`).
4. Hold check (GU-96, GU-103) for the `auth.roles.assign` path, measured **at A** (where the right was found): the caller holds the role's Allow keys at A, and on removal can lift its Denies at A. Admins pass.
5. `IRoleAssignmentRule`s run last, with `RoleAssignmentContext` gaining the scope.

Cost: at most one cached check per ancestor; chains are short.

**Last admin** (`LastAdminGuard`):
- System: the last Active System Admin cannot be removed or leave (`LAST_SUPERADMIN`, code kept).
- A scope directly under System (a top-level tenant): the last Active Admin cannot be removed or leave (`LAST_ADMIN`).
- Deeper scopes: no guard. By induction every top-level scope keeps an Admin, and an Admin there holds `auth.roles.assign` at an ancestor of every scope below, so nobody below can be locked out (Requirement 7.3).

### 5.4 Membership service

`IMembershipService` (Auth.Services, `AddAuthorized`) gains scope-aware operations:

| Operation | Rule |
|---|---|
| `AddMemberAsync(userId, scope)` | Caller holds `auth.members.manage` at S, or at an ancestor together with `auth.scopes.manage-below` (same search as §5.3). Checked by the service, not the interceptor. Target has an Active membership at S's parent (`ParentMembershipId` set), else 409 `NOT_A_MEMBER`. **Not allowed directly under System** (top-level tenants): those memberships come from organization creation, invitations and join links, so a person is never added to an organization without consent (400). |
| `AddSystemMemberAsync(email)` | System Admin only. The person must already have a user record (signed in or signed up at least once, with or without an organization); otherwise 404. The first System member comes from the setup wizard. After adding, a System Admin assigns System Admin (or another System role) as a separate step. Inviting someone who has never signed in to System is a later story. |
| `RemoveMemberAsync(userId, scope)`, leave | Cascade: the membership at S and every membership below it (`GetSubtreeAsync`) become Inactive, and their assignments are removed, in one transaction; then `ScopeAccessRevoker` (was `TenantAccessRevoker`) evicts caches and revokes sessions as today. Removing a member still needs the right to remove each role they hold at S (today's rule). |
| `ListMembersAsync(scope)` | `auth.members.read` at the current scope (the interceptor); paged, with each member's roles at S. |

**Membership rule per level (task 13, agreed with Rob).** The parent gate above became a rule chosen per level at registration: `AnyAncestor` (default: an Active membership at any scope above, up to System; the new membership hangs under the nearest one), `Parent` (the gate as first designed), `None` (no direct add, `INVITATION_REQUIRED` 400, until invitations to any scope, GU-109). The cascade follows the rule of each level below: `Parent` ends with its parent; `AnyAncestor` moves under the nearest other Active membership above and stays (ended when none is left); `None` is detached. New parents found outside the subtree are locked before the subtree and re-checked after the lock (409 when one ended meanwhile).

Flows that grant roles add the membership first (Requirement 6.3a): organization provisioning (Tenant membership, then Tenant Admin), invitation and join-link acceptance (Tenant membership, then the role), `DefaultRoleAssigner` (only for an existing Active Tenant membership), the setup wizard's first admin (System membership, then System Admin). `UserRoleService.AssignRoleAsync` no longer calls `EnsureMembershipAsync`.

### 5.5 Cache

- Permissions: `permissions:{userId}:{scopeId}` (one key per scope checked; the counted chain is derived from the scope). It replaces both `permissions:{u}:{t}` and `permissions:chain:{u}:{t}`.
- Versions: `PermissionCacheVersions` keyed by scope id instead of tenant id (same `ConcurrentDictionary<Guid,long>`), plus the user version. An entry stores the versions of **every scope in the full chain** of the checked scope (not only the counted ones) and is reloaded when any moved on.
- Bumps: role policy links, policy permissions and policy deletes bump the **owner scope** of the role or policy. The owner is always in the full chain of every scope where the role is assigned (§5.3 step 1), so every affected entry reloads, including a case whose counted chain stops at the case while the role is owned at System. Assignments and memberships bump the user.
- Chains: `scope-chain:{scopeId}` (§3.3).

### 5.6 Keys

- `PermissionKeysAuth.SettingsManageTenant` (`settings.manage.tenant`) becomes `SettingsManage` (`settings.manage`, "Manage Settings"). `SettingsAuthorizer` uses it with today's rules; GU-91 moves it onto the hierarchy.
- `SystemOnly` keys may appear only in policies owned at System, and such a policy can be attached only to roles assignable at System (closing the gap that owned-above policies would open).

## 6. Token and session (105a, 105b)

- New optional claim **`scp`** = `{levelKey}:{scopeId}`, written only when the current scope is below the tenant (or not a tenant at all). `tid` stays the owning tenant (or absent). `role` claims list the names of roles counted at the current scope.
- `JwtCurrentScope` parses `scp`; an unknown level key or a malformed value is ignored (falls back to the tenant) and logged.
- **`POST /auth/set-scope`** (`AuthController` → `AuthSessionService.SetScopeAsync(userId, levelKey, scopeId, authTime)`):
  1. Resolve the level and the chain; unknown scope: 404.
  2. Allowed when the caller is a System Admin, has an Active membership at the scope, holds a role counted there (an inherited Admin acting in a child tenant), or holds `auth.scopes.manage-below` above it (an Admin above entering a workspace; task 9). Otherwise 403. The System scope gives a tenantless session.
  3. Absolute lifetime and session policy of the owning tenant, as set-tenant.
  4. Reissue with `tid` = owning tenant and `scp` = the scope; same cookie or body handling as set-tenant.
- `POST /auth/set-tenant` clears `scp`. It also accepts a tenant where the caller holds an inherited role but no membership, using the same check (so a parent's Admin can enter a child tenant).
- `GET /auth/me` adds `scope: { levelKey, scopeId, name, chain: [{ levelKey, scopeId, name }] }`.
- `GET /auth/me/scopes?level=&parent=` lists the scopes a user can switch to under a parent, for the picker (memberships at that level, or every child when the user may manage below the parent: System Admin, an Admin at or above it, `auth.scopes.manage-below`).
- Refresh (endpoint and sliding middleware) keeps `scp` while the scope still exists with `tid` as its owning tenant; otherwise the new token's scope is the tenant.
- **Interim in 105a (task 4), replaced in task 9 (done):** set-scope and the picker require an Active membership in the scope's owning tenant (no System Admin bypass yet); the System scope cannot be selected until the System tenant goes away in 105b; `/auth/me` `scope` is `null` for a tenantless session.

## 7. First admin and scope lifecycle (105b)

```csharp
public interface IScopeLifecycleService
{
    Task<OperationResult> CanCreateUnderAsync(ScopeRef parent, Guid creatorUserId, CancellationToken ct = default);
    Task<OperationResult> OnScopeCreatedAsync(ScopeRef scope, Guid creatorUserId, CancellationToken ct = default);
    Task<OperationResult> OnScopeDeletedAsync(ScopeRef scope, CancellationToken ct = default);
}
```

Agreed with Rob in task 9b:

- **Who may create** (`CanCreateUnderAsync`): an Active member of the parent scope or a System Admin; directly under System anyone signed in (organization creation decides). Checked before the app saves anything (403).
- **Created** (`OnScopeCreatedAsync`): in one auth transaction, the creator's membership at the new scope (under their membership of the parent; none directly under System), then the level's built-in Admin role (source Provisioning). A System Admin who is not a member of the parent gets neither: they can already enter and manage it. Organization provisioning runs the same steps inside its own transaction.
- **Two contexts, no shared transaction**: the app's scope row and the auth rows may be in different databases. The app saves its row, calls `OnScopeCreatedAsync`, and deletes the row again if that fails (the sample's `WorkspaceService.AddAsync`).
- **Deleted** (`OnScopeDeletedAsync`), called before the app deletes its row: in one auth transaction the memberships at the scope and every membership below them (deepest first), their assignments, and the roles and policies the scope owns are deleted (`IScopeCleanupRepository`). Access data has no meaning without its scope, so it is cascaded rather than blocking the delete; whether the scope's own business data blocks a delete is the app's rule. Refused with 409, nothing changed, while a role it owns is used elsewhere (assigned at another scope, offered by an invitation, a join link or another tenant's default role) or a policy it owns is attached to a role owned elsewhere. Then the chain cache is evicted, the owner version bumped and each member's access ended. If it fails, the app keeps its row.
- There is no tenant deletion path yet; it calls `OnScopeDeletedAsync` when one is added. Setting values stored at a deleted scope are the settings module's to clean up (not done here; modules stay independent).

## 8. API and web (105c)

### 8.1 Endpoints

| Endpoint | Change |
|---|---|
| `GET /api/roles`, `GET /api/policies` | list at the current scope: owned here and above, with `ownerLevelKey`, `ownerScopeId`, `ownerName`, `isInherited`; filters `ownerLevel`, `assignableLevel` |
| `POST /api/roles` | `assignableLevelKey` (default: the current scope's level; else a level below it, 400 otherwise, agreed with Rob in task 10); owner = current scope |
| `POST /api/policies` | owner = current scope |
| writes to an inherited role or policy | 403: inherited roles and policies are read-only and changed at their owner scope (agreed with Rob in task 8b, kept in task 10) |
| `GET /api/members` | members of the current scope, paged |
| `POST /api/members` | body `{ userId }`: add at the current scope (§5.4) |
| `DELETE /api/members/{userId}` | remove at the current scope, with cascade |
| `POST/DELETE /api/members/{userId}/roles/{roleId}` | optional `?level=&scope=` (default: the current scope); the scope must be the current one or below it, else 404 (agreed with Rob in task 10) |
| `GET /api/members/{userId}/permissions` | optional `?level=&scope=` (at or below the current scope; `?tenantId=` still works) |
| `GET /api/system/members`, `POST /api/system/members` (body `{ email }`), `DELETE /api/system/members/{userId}` | System Admin only; System members, add an existing user, remove (last System Admin protected) |
| `GET /api/scopes/levels` | registered levels (key, name, parent, inherit, nesting) |
| `GET /api/scopes/{levelKey}/{scopeId}/children?level=` | paged children of one level (FilterParams), only within the caller's reach: every child for someone who may manage below the parent, else the children they are a member of (the picker's rule, agreed with Rob in task 10) |

Error codes added: `NOT_A_MEMBER` (409). Everything else keeps its codes.

### 8.2 Web console

- **Scope picker** in the top bar, right of the organization: shows the current scope's chain as breadcrumbs, opens a dialog listing switchable scopes (`/auth/me/scopes`), calls set-scope, then reloads the session the way switching tenants does.
- **Roles and policies pages**: an Owner column, a "Inherited" chip and read-only details for inherited rows, an Assignable level column and filter; the create form asks the assignable level.
- **System members page** (System Admins only): list, add by email, remove, assign System roles.
- **Members page**: members of the current scope; Add member (from members of the parent scope) below the top level; per-member roles at this scope; assign only roles assignable here.
- **Member permissions page**: a scope selector; the source column shows level, scope, role, policy.
- Renames in the UI: SuperAdmin to System Admin, TenantAdmin to Tenant Admin.

## 9. Testing

- **Unit**: counted scopes (inherit on/off, nesting, broken chain); evaluator with scopes (Deny at own Admin scope, Deny from above); `RoleGrantPolicy` (assignable level, non-member, upward search, hold check at A); `LastAdminGuard` (System, top level, deeper); membership rules (the level's membership rule: Parent, AnyAncestor, None; top-level direct add refused; cascade that ends, moves or detaches by rule); `JwtCurrentScope` parsing; level registration validation; `ScopeLevelSeeder` sync.
- **Integration (Postgres)**: Tenant and Workspace hierarchies; chains and caching; set-scope (member, inherited Admin, System Admin, refused); grants at a workspace; a parent tenant's Admin counting in a child tenant but not in a workspace until assigned; membership cascade; first admin on workspace create; the three setups of D3 (`WithoutTenantLevel`, tenants only, tenants and workspaces); migration guards.
- **Query counts** (`QueryCounts` fixture): a check at a tenant is 3 queries cold (System Admin, chain, grants) and 1 warm (System Admin), whatever the tenant depth; at a workspace at tenant depth 4 (chain length 6) it is 4 cold (the chain takes one query per level: the workspace, then the tenant with its parents) and 1 warm (agreed with Rob in task 7); a member list page is a fixed number of queries with about 10,000 workspaces.
- **Web**: picker, roles and members pages, permissions page scope selector.
- All existing suites are updated for the renames and the scope model. Baselines: unit 2302, integration 738, sample 30, web 248.

## 10. PR plan

Because of the renames (`UserTenant` in 62 files, `TenantAdmin` in 106, `SuperAdmin` in 77, `SettingLevel` in 51, mostly tests), the three agreed PRs are split into smaller ones at natural boundaries:

| PR | Content |
|---|---|
| **105a-1** | `ScopeLevel` and registration, sync seeder, registry, `SettingLevel` replaced, key lookups, `SettingScopeEntry` non-null System id, sample migration, reset script |
| **105a-2** | `ScopeRef`, hierarchies (System, Tenant, Flat, sample Workspace), chain service, `ICurrentScope`, `scp` claim, set-scope, `/auth/me` scope |
| **105b-1a** | Task 5: auth migration: memberships, scoped roles, policies and assignments, built-in Admin roles, System tenant removed, reset script; the tenant bridge (§4.5) |
| **105b-1b** | Task 6: scoped repositories |
| **105b-2** | Permission service at a scope, evaluator, cache, interceptor, System Admin rename, key rename |
| **105b-3** | Granting, last admin, membership service, lifecycle, flows updated (provisioning, invitations, join links, default role, setup wizard) |
| **105c-1** | API changes (§8.1) and docs (ARCHITECTURE.md, API guide, BUILD_PHASES.md) |
| **105c-2** | Web console (§8.2) and TESTING.md part |

## 11. Decisions for Rob

1. **One built-in Admin role per level, owned at System** (§4.2), instead of one TenantAdmin row per tenant as today. Fewer rows, one place to see "Tenant Admin", and the evaluator finds admins by flag. Agreed.
2. **No direct add under System** (§5.4): people join a top-level tenant only through organization creation, invitations or join links. Below that, a manager adds members of the parent scope directly. System members are added by a System Admin from existing users (the first by the setup wizard). Agreed.
3. **Last-admin guard only at System and top-level scopes** (§5.3), because an Admin above can always repair anything deeper. Agreed.
4. **Dev reset wipes Keycloak too** (§4.4), and the setup wizard runs again from the start. Agreed.
5. **PR split into seven** (§10) instead of three. Agreed.

## 12. Gap analysis (agreed with Rob)

| # | Gap (checked in code) | Resolution |
|---|---|---|
| G1 | `InvitationService.GetGrantableRoleAsync` and `JoinLinkService.GetGrantableRoleAsync` require `role.TenantId == tenantId`; the default role does the same | The role must be assignable at the Tenant level and owned in the tenant's chain (a System-owned role can be offered). Invitations and join links keep `TenantId` (isolation, §1). |
| G2 | `UserRoleChangedHandler`, `RolePolicyChangedHandler`, `PolicyPermissionChangedHandler` evict by `TenantId` from event metadata | They bump scope versions: role and policy events carry the owner scope; assignment and membership events bump the user (§5.5). |
| G3 | About 20 `TENANT_REQUIRED` checks in the role, policy, member, user-role services | Removed there: these work at any scope, including System for System Admins. Invitations and join links keep them. |
| G4 | A tenantless session's current scope is System, where the user is not a member | `/auth/me` returns `scope: null` when the user has no membership and no counted role at the current scope (and is not a System Admin); the console keeps showing "No current tenant". |
| G5 | `SystemTenantContext` / `SystemCurrentUser` exist for SDK and background jobs; no scope equivalent | `FixedCurrentScope(ScopeRef)` in GroundUp.Services/Scopes (no auth dependency, so an app without the auth module can use it). |
| G6 | `UserRepository.MergePendingUserAsync` moves memberships and roles of an invited placeholder user | Moves scoped memberships with their `ParentMembershipId` links and assignments; when both users have a membership at the same scope, the Active one is kept and the other's children are re-pointed to it. |
| G7 | Invitations create Pending tenant memberships | The parent rule needs an Active parent, never Pending. Accepting activates the tenant membership. Child memberships are never reactivated automatically when a parent becomes Active again. |
| G8 | `RoleRepository.GetUsageAsync` counts holders in the role's tenant only | Counts assignments at every scope, plus invitations, join links and default-role use. |
| G9 | `GET /api/roles/{id}/members` / `ListRoleMembersAsync` require the role in the current tenant | Lists holders at the current scope; the role must be visible there (owned at the scope or above). |
| G10 | `GET /auth/me/tenants` and set-tenant's auto-select read all memberships | Tenant-level memberships only; other levels come from `/auth/me/scopes`. |
| G11 | A membership cascade can race an assignment insert | The assignment's membership check and insert run in one transaction with the membership row locked (`SELECT … FOR UPDATE`, in the Postgres repository); the cascade locks the same rows, top down. |
