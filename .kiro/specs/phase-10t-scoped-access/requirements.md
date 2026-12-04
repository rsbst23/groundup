# Requirements: Scoped Access (GU-105)

## Context

GU-105 implements the scope and access model in [model.md](model.md). Roles, policies and role assignments move from "per tenant" to "per scope", where a scope is a level plus an id (System, a tenant, a workspace, or an app-defined level). It blocks GU-91 (settings pages), which then uses the hierarchy and the scoped permission check.

GU-101 (a self-contained database per level, such as case databases) stays a separate design story. GU-105 keeps everything in one database.

What exists (checked):
- **Levels** are settings-only: `SettingLevel (Name, Description, ParentId, DisplayOrder)` in `GroundUp.Core/Entities/Settings`. The app's DbContext owns the table (`GroundUpDbContext` applies the settings configurations; `AuthDbContext` excludes them). `DefaultSettingLevelSeeder` seeds System and Tenant. Several places find levels by name ("System", "Tenant"): `DefaultScopeChainProvider`, `SettingsAuthorizer`, `SessionPolicyProvider`, `SessionPolicyWriteValidator`, `SetupWizardService`. `ParentId` is not read anywhere.
- **Hierarchy.** Only tenants have one (`Tenant.ParentTenantId`, `ITenantAncestryQuery`, depth limit 32). No service creates child tenants (`TenantRepository.AddAsync` only accepts a child of the current tenant). Nothing describes a workspace.
- **Roles and policies** are `ITenantEntity` (`Role.TenantId`, `Policy.TenantId`), read through `BaseTenantRepository` (current tenant only). Names are unique per tenant (`ROLE_NAME_TAKEN`, `POLICY_NAME_TAKEN`). A role links only to policies of its own tenant. `RoleType` (System, Application, Workspace) is a label; only System drives logic.
- **Assignments.** `UserRole (UserId, RoleId, TenantId, Source)`, unique per source. A grant counts only with an Active `UserTenant` membership in the same tenant (`HeldThroughActiveMembership`).
- **System tenant.** SuperAdmin is a `RoleType.System` role with a `FullAccess` policy in a seeded System tenant (`AuthRoleNames.SystemTenantId`), plus a membership there. `RoleKinds` classifies roles as SuperAdmin, TenantAdmin (built-in role named TenantAdmin) or Other.
- **Permission check.** `HasPermissionAsync` evaluates the current tenant only. `HasPermissionForTenantAsync` and `GetEffectivePermissionsAsync` walk the tenant chain (GU-103). `PermissionEvaluator`: a Deny anywhere wins, except a Deny in a tenant where the user is TenantAdmin; TenantAdmin (by role name) is AllowAll. SuperAdmin skips everything. Without a current tenant, nothing is granted. Cache keys `permissions:{u}:{t}` and `permissions:chain:{u}:{t}`, versions per user and per tenant.
- **Enforcement.** `[RequiresPermission]` on service interfaces through `AuthorizationInterceptor` (a `DispatchProxy`), which calls `HasPermissionAsync` (current tenant).
- **Granting.** `RoleGrantPolicy`: SuperAdmin role by SuperAdmin only; TenantAdmin by a TenantAdmin of that tenant or SuperAdmin; other roles also by a holder of `auth.roles.assign` in the role's tenant, who must hold the role's Allow keys (and be able to lift its Denies on removal). `LastAdminGuard` protects the last TenantAdmin and the last SuperAdmin.
- **Token.** Claims `sub`, `tid`, `email`, `name`, `role` (roles in the tenant plus system roles), `auth_time`. `POST /auth/set-tenant` checks an Active membership and reissues the token. A tenantless token has no `tid` and no roles. `JwtTenantResolutionMiddleware` fills `ITenantContext` from `tid`. Nothing carries a scope.
- **First admin.** `OrganizationProvisioningService` creates the tenant, a built-in TenantAdmin role (no policies, AllowAll by name) and grants it to the creator.
- **Keys.** `PermissionKeysAuth.All` is the static catalogue; `settings.manage.tenant` is used only by `SettingsAuthorizer`.
- **Sample.** `Project : BaseEntity, ITenantEntity, IAuditable` (`Name`, `Description`, `TenantId`, no FK), plain CRUD.

## Decisions (with Rob)

| # | Decision |
|---|---|
| D1 | The model in [model.md](model.md) is the target. Anything owned at scope S applies to S and below; nothing flows up or sideways. |
| D2 | **Levels are a shared entity**, used by auth, settings and later modules. Auth must not depend on settings for them. Each level has a stable `Key` and an **inherits roles from parent** flag (Tenant on, Workspace off). |
| D3 | Every level below System is **optional**. Three setups must work: no tenant (System only, or the app's own levels), tenants only, and several levels. |
| D4 | Roles and policies can be **owned at any scope**. A role has a **level**, which limits where it can be assigned. An assignment is **user + role + scope**. Policies attach to roles only. |
| D5 | **Explicit by default where the flag is off**: at a non-inheriting level only roles held at that scope count. |
| D6 | **Managing below**: `auth.roles.assign` counted at a scope allows assigning at that scope and any scope below, including non-inheriting levels. |
| D7 | **Each level has a built-in Admin role**; whoever creates a scope gets it there. TenantAdmin becomes the Tenant level's Admin; **SuperAdmin is renamed System Admin**, the System level's Admin. |
| D8 | **Deny wins** anywhere in the counted chain (GU-103), with GU-103's two exceptions: System Admin is never restricted, and a Deny at scope S does not restrict S's own Admins. |
| D9 | The **current scope travels in the token** as an optional, generic claim (level and id), for cookie and bearer alike. A set-scope endpoint validates and reissues, like set-tenant. |
| D10 | One key **`settings.manage`** for every level; `settings.manage.tenant` is renamed. |
| D11 | Nothing is deployed beyond dev: **new migrations, no data carry-over**. A script that deletes the dev auth and settings data is supplied with the migrations. |
| D12 | PRs: **105a** levels, hierarchy and scope claim; **105b** roles, policies, assignments and the permission check; **105c** API and web changes for roles and members. |
| D13 | **Levels are defined in code; scopes are data.** The app registers its levels (for example System > Tenant > Case) with their hierarchies; startup syncs them to the level table so they have ids. Instances (each tenant, each case) are rows in the database. Levels are not created or edited at runtime. |
| D15 | **System is an ordinary level with exactly one scope**, which has a fixed id. The seeded System tenant goes away. Roles, policies, assignments, memberships and setting values at System use the same columns and code as every other level; no scope id is null. An app without multi-tenancy registers System plus its own levels (or System alone), and nothing branches on "multi-tenant or not". |
| D16 | **Membership at every level**: user + scope + status. A membership at S needs an Active membership at S's parent, except directly under System. A role assignment at S needs an Active membership at S; **assigning a role to a non-member is refused** (the membership is never created implicitly). A member may have no role. Ending a membership at S ends the memberships and assignments below S. |
| D17 | **System membership is only for system administrators.** Nobody becomes a System member by signing in; it is granted explicitly, like any membership. |
| D18 | **System Admin has permission everywhere**, at every scope and level, including non-inheriting ones. |
| D14 | Out of scope: policies assigned to users, per-permission exceptions, blocking assignment from above, per-level databases (GU-101), item-level security (GroundUp.Security), child-tenant creation, invitations and join links below the Tenant level. |

## Requirements

### Requirement 1: Shared levels (105a)

1. A level entity in `GroundUp.Core` (working name `ScopeLevel`) replaces `SettingLevel`: `Key` (stable, unique, lower case), `Name`, `Description`, `ParentLevelId`, `DisplayOrder`, `InheritsRoles`.
2. System is the one root level (no parent). It has **exactly one scope, with a fixed id** (D15), registered and seeded like any other scope.
3. Levels are **registered in code** (D13), each with its key, name, parent level, inherit flag and hierarchy. Startup syncs the registrations to the level table (insert missing, update names and flags, never delete a level that has data; log a warning for a table row with no registration). The settings admin API no longer creates, changes or deletes levels; it lists them.
4. Code that found levels by name finds them by `Key` (`system`, `tenant`): the chain provider, the settings authorizer, the session policy provider and validator, the setup wizard.
5. Settings definitions and values reference the shared level (`AllowedLevelNames` become level keys).
6. Without the auth module, settings still work with the System and Tenant levels as today.

### Requirement 2: The scope hierarchy (105a)

1. A hierarchy interface (working name `IScopeHierarchy`), one per level, answers for a scope of its level:
   - whether the scope exists, and its display name;
   - its parent scope (level and id); System's scope for a top-level scope;
   - a page of its children of a given child level, searchable by name.
   The System level's hierarchy is built in: one scope, no parent.
2. A **scope reference** type (working name `ScopeRef(LevelId, ScopeId)`, both required) is used everywhere a scope is passed. `SettingScopeEntry` is the settings form of it or is replaced by it (design decides).
7. The **owning tenant** of a scope (for `ITenantContext`) is the nearest Tenant-level scope in its chain, or none. It is derived from the chain, so hierarchies need not answer it, and an app without a Tenant level never has one.
3. A **chain** query walks from a scope up to System through the hierarchies, most specific first, with a depth limit (32, as `ITenantAncestryQuery`). An unknown scope or a broken chain gives no chain (and so no permission), logged as a warning.
4. The auth module ships the **Tenant** hierarchy over `ParentTenantId`, reusing the cached tenant chain (GU-103): a tenant's parent is its parent tenant, or System for a top-level tenant.
5. The **sample** adds a **Workspace** level (inherits roles: off) and a hierarchy over `Project`: a project's parent is its tenant; a tenant's workspace children are its projects.
6. A level without a registered hierarchy has no scopes and is refused wherever a scope of it is given (400).

### Requirement 3: The current scope (105a)

1. An abstraction (working name `ICurrentScope`) gives the request's current scope: the token's scope claim when present, else the current tenant, else System.
2. The token gains an optional scope claim (level key and scope id). Tenantless tokens and tokens without it keep working.
3. `ITenantContext` keeps meaning "the owning tenant of the current scope", so tenant-filtered repositories work unchanged; `tid` stays the owning tenant.
4. **Set-scope** (`POST /auth/set-scope`, body: level key and scope id; empty for the tenant itself) checks that the scope exists and that the caller has an Active membership there or a role that counts there (Requirement 5); then it reissues the token the same way set-tenant does (absolute lifetime, session policy, cookie or body).
5. Set-tenant clears the scope claim (the new current scope is the tenant).
6. `/auth/me` returns the current scope: level key, scope id, display name, and the chain above it (key, id, name), so a client can show where it is.

### Requirement 4: Roles and policies owned at any scope (105b)

1. `Role` and `Policy` carry an **owner scope** (level and scope id) instead of `TenantId`. They also keep the owning tenant (or none) so tenant-filtered reads and the Tenant cascade keep working (design decides whether this is a column or derived).
2. A role also has an **assignable level**: it can be assigned at scopes of that level only, at its owner scope or below.
3. A role can attach a policy owned at the role's owner scope **or above** it.
4. Names are unique per owner scope, ignoring case (`ROLE_NAME_TAKEN`, `POLICY_NAME_TAKEN`).
5. Lists at the current scope show roles and policies owned at the current scope and above it. Those owned above are read-only; only callers who manage the owner scope change them.
6. Creating, changing and deleting a role or policy at scope S needs `auth.roles.write` / `auth.roles.delete` / `auth.permissions.write` counted at S (Requirement 5). The existing rules stay: built-in roles cannot be renamed, deleted or given policies (`ROLE_IS_BUILT_IN`); in-use roles and policies cannot be deleted (`ROLE_IN_USE`, `POLICY_IN_USE`); System-only keys stay out of policies owned below System.
7. `RoleType` is replaced by the assignable level (System roles are roles whose level is System). The special cases for the System tenant in the role and policy services go away (D15).

### Requirement 5: Assignments and the permission check (105b)

1. `UserRole` becomes **user + role + scope + source**, unique on all four. The scope must be of the role's assignable level, at or below the role's owner.
2. **Counted scopes** for scope S: S, then each parent while the level of the scope just visited inherits roles (model §6). System is walked like any other parent; there is no separate System-role lookup.
3. The **check at scope S**: the user's roles assigned at the counted scopes, through Active memberships there (Requirement 6), their policies, then GU-103's rules (D8). A level's Admin role is AllowAll at its scope (the generalised TenantAdmin).
4. `IPermissionService` gains a check at a given scope and an effective-permissions report at a given scope, with the source of each Allow and Deny (scope, role, policy), as GU-103's report does for tenants. `HasPermissionAsync` and `[RequiresPermission]` use the **current scope**. `HasPermissionForTenantAsync` becomes the check at the tenant's scope.
5. **Behaviour change, intended**: at the current tenant, a parent tenant's roles now count (Tenant inherits), so `HasPermissionAsync` and the `[RequiresPermission]` interceptor agree with `HasPermissionForTenantAsync`.
6. **Without a tenant** the check works the same way: the chain is the app's levels and System.
7. Cache per user per counted chain, with versions per user and per scope; a change to a role, policy, assignment or level bumps the right versions. Query cost depends on the chain's depth, not on the number of scopes.

### Requirement 6: Membership (105b)

1. `UserTenant` becomes a membership at any scope: **user + scope + status** (Active, Inactive, Pending as today), unique per user and scope.
2. A membership at S needs an Active membership at S's parent scope, except when the parent is System (D16, D17). Example: a user must be an Acme West member to become a Case 1042 member, but need not be a System member to become an Acme member.
3. A role can be assigned at S only to a user with an Active membership at S; otherwise the assignment is refused (new error code, working name `NOT_A_MEMBER`; the design fixes its name and status). Assigning a role never creates or reactivates a membership. An assignment counts only while that membership is Active. Today's implicit membership creation in `UserRoleService.AssignRoleAsync` (including the System membership for SuperAdmin) goes away.
3a. Flows that grant a role add the membership first as their own step: organization provisioning, invitation acceptance, join links, the default role, and the setup wizard's first admin.
4. A member may hold no role; roles can be assigned later.
5. Ending a membership at S (leave, removal) ends the user's memberships and assignments at S and every scope below it, through `TenantAccessRevoker` (generalised).
6. **Inherited roles need no membership where they count**: a parent tenant's Admin acts in a child tenant through the parent membership and assignment.
7. **System membership** is granted explicitly, only to system administrators (D17). The setup wizard's first admin gets it with System Admin.
8. Members are listed per scope (`GET /api/members` at the current scope); adding a member at a scope without a role is possible (Requirement 9).

### Requirement 7: Granting and first admin (105b)

1. Assigning or removing a role at scope S is allowed for: System Admin; an Admin counted at S; or a holder of `auth.roles.assign` counted at S **or at any scope above S** (D6), who must hold the role's Allow keys at S (and be able to lift its Denies on removal), as GU-96 and GU-103 require today.
2. An Admin role of a level can be granted at S only by System Admin or an Admin counted at S or above.
3. **Last admin**: the last Active Admin of a scope cannot be removed, nor leave, when nobody above could assign a new one (no Admin or `auth.roles.assign` holder counted above). The last System Admin stays protected (`LAST_SUPERADMIN` keeps its code).
4. **First admin**: every level gets a built-in Admin role when the level is registered; creating a scope assigns it to the creator. Organization provisioning does this for tenants; the sample does it for a new workspace (Project).
5. SuperAdmin is renamed **System Admin**, the System level's Admin, assigned at the System scope with a System membership. The seeded System tenant, its `FullAccess` policy and its membership rows go away (D15); the setup wizard and identity bootstrap assign System Admin at the System scope.
6. **System Admin passes every check at every scope**, including non-inheriting levels such as a case, and is never restricted by a Deny (D8). This is the one rule that names a level. Everything else about System follows the general rules.

### Requirement 8: Permission keys (105b)

1. `settings.manage.tenant` is renamed `settings.manage` ("Manage Settings": create, change and delete setting values at a scope). The seeder, the settings authorizer and the docs use the new key.
2. The settings authorizer keeps today's rules (current tenant, System for System Admin) until GU-91 moves it onto the hierarchy; only the key changes here.

### Requirement 9: API and web (105c)

1. Roles API: owner scope and assignable level on create and read; lists at the current scope with an "owned above" (read-only) marker; filter by level.
2. Policies API: owner scope on create and read; same "owned above" marker.
3. Members API: members listed per scope; add a member at a scope without a role (the user must be a member of the parent scope) and remove one; assignments listed with their scope (level, id, display name); assign and remove at a scope (`POST/DELETE /api/members/{userId}/roles/{roleId}` take the scope, defaulting to the current scope); a member's effective permissions at a scope with sources.
4. Levels API: `GET /api/scopes/levels` (keys, names, parents, inherit flags) and `GET /api/scopes/{levelKey}/{scopeId}/children?level=` (paged) for pickers.
5. Web: a **scope picker** in the top bar (next to the organization) that calls set-scope; role and policy pages show the owner and mark inherited ones read-only; the member page lists assignments per scope and assigns at a chosen scope; the effective-permissions page takes a scope.
6. Existing error codes keep their meaning; new ones only where listed in the design.

### Requirement 10: Data and migrations

1. New EF migrations in `GroundUp.Auth.Data.Postgres` and the sample's context; existing rows are not carried over (D11).
2. A **dev reset script** (PowerShell plus SQL) deletes the auth and settings data and lets the seeders run again; documented in TESTING.md.
3. Setting values at System use the System scope's fixed id, so the GU-91 unique index needs no null handling.
4. The shared level table lives in the app's database with the other framework tables; auth refers to levels by id without a cross-context foreign key (as `Project.TenantId` does today), and checks them through the level service.

### Requirement 11: Tests and docs

1. Unit tests: chain walk with inherit on and off; counted scopes; Deny and Admin rules per scope; System Admin; memberships at every level (parent gate, auto-create on assign, member without role, cascade on leave); granting from above; last admin; set-scope validation; tenantless app.
2. Integration tests (Postgres): Tenant and Workspace hierarchies; assignments at a workspace; a parent tenant's roles counting in a child tenant but not in a workspace; set-scope; membership gate; the three setups of D3.
3. Query counts: a check at depth 5 and with about 10,000 workspaces is a fixed number of queries.
4. Web tests for the picker, the role and member pages.
5. Docs: ARCHITECTURE.md (levels, hierarchy, scopes, counted chain, granting), the API guide, TESTING.md (reset script and a scoped-access part), BUILD_PHASES.md, and model.md kept in step.

