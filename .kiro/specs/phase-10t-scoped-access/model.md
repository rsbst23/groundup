# Scope and Access Model

Reference for how scopes, roles, policies, permissions and settings fit together in GroundUp.
Agreed with Rob during the GU-91 backlog review (November 2026). Specs that build on it link here.

## 1. Scopes

- A **scope** is a level plus an id: `(Level, ScopeId)`. System is an ordinary level that has exactly one scope, with a fixed id. There is no fake System tenant and no null scope id.
- A **level** is a kind of scope: System, Tenant, Workspace, or whatever the app defines. Tenant is one level among others, not special.
- Levels form a tree, with System at the top. Example: System → Tenant → child Tenant → Workspace.
- Every level below System is **optional**. An app may have no tenants (System only, or its own levels), tenants only, or several levels. Code never branches on "multi-tenant or not"; it walks whatever levels are registered.
- **Levels are defined in code** (System, Tenant, Case); **scopes are data** (each tenant, each case is a row). Startup syncs the registered levels to the level table.
- The app tells GroundUp each scope's parent and children through a **hierarchy** interface, one per level. GroundUp ships the Tenant hierarchy (`ParentTenantId`). The sample adds Workspace over its `Workspace` entity (`Project` until GU-105 task 9b).
- A level row carries a stable **key** (for example `workspace`) besides its display name.

Example used below:

```
System
└── Acme                  (Tenant)
    ├── Acme West         (Tenant, child of Acme)
    │   └── Case 1042     (Workspace)
    └── Acme East         (Tenant, child of Acme)
```

## 2. The one rule

> Anything owned at scope S applies to S and everything below it. Nothing flows up, and nothing crosses to siblings.

Settings values, role definitions and policy definitions all follow it. Permissions follow it too, limited by the inheritance flag in section 5.

## 3. The current scope

- Each request has a **current scope**: the most specific scope of the session (for example Case 1042, else Acme West, else System).
- It travels in the **token** as an optional, generic scope claim (level plus id), so it reaches every request on web (cookie) and mobile (bearer) alike.
- A **set-scope** endpoint checks that the scope lies inside the session's allowed tree and reissues the token, the same way set-tenant does today.
- With no scope claim, the current scope is the tenant (when there is one), else System.

## 4. Roles and policies

| | Defined at (owner) | Used where | Assigned to users |
|---|---|---|---|
| **Policy** | any scope | by roles at that scope and below | never directly |
| **Role** | any scope | at that scope and below | yes, at a specific scope |

- A **policy** is a set of permission keys, each Allow or Deny (GU-103).
- A **role** links to policies. It also has a **level**, which limits where it can be assigned. A Workspace role can only be assigned at workspace scopes.
- An **assignment** is user + role + scope. One user may hold different roles at different scopes: RoleA at Acme, RoleB at Workspace 1, RoleC (or RoleB again) at Workspace 2.
- Policies attach to roles only. Assigning policies to users directly is not supported, because it would add a second path to the same result.

## 4a. Membership

- A **membership** is user + scope + status, at any level.
- A membership at S needs an Active membership at S's parent, except directly under System. Example: Tenant A has users A, B and C; user A is assigned to Case 1, users B and C to Case 2. Each must be a member of Tenant A first.
- A role can be assigned at S only to a member of S. **Assigning a role never creates a membership**; add the member first.
- A member may hold **no role**; roles can be assigned later.
- Ending a membership at S ends the memberships and assignments at S and below it.
- Inherited roles need no membership where they count: a parent tenant's Admin acts in a child tenant through the parent membership.
- **System membership is only for system administrators.** It is granted explicitly; signing in does not make anyone a System member.

## 5. Inheritance per level

Each level has an **"inherits roles from parent"** flag.

- **On:** roles held at the parent scope (and further up, while the flag stays on) also count here. Tenant is on, so a parent tenant's roles flow into child tenants, as in GU-103.
- **Off:** only roles held at this scope count. Workspace is off, so access to a case is explicit.

Example: Pat holds Admin at Acme.
- In Acme West (Tenant, inherits): Pat's Acme roles count, so Pat has admin rights.
- In Case 1042 (Workspace, does not inherit): Pat's Acme roles do not count. Pat has no access to the case's content unless assigned a role in Case 1042.

## 6. The permission check

To decide whether a user may do `key` at scope S:

1. Walk up from S. Collect the scopes whose roles count: S itself, then each parent while the level of the scope just visited inherits.
2. Collect the user's roles assigned at those scopes (through Active memberships there), and their policies. System is walked like any other parent.
3. If any policy has **Deny** for the key, refuse (AWS rule: an explicit Deny anywhere wins). A Deny at scope S does not restrict S's own Admins.
4. Otherwise allow if any policy has **Allow** for the key. A level's Admin role allows everything at its scope.
5. System Admin has permission everywhere, at every scope including non-inheriting levels, and is never restricted.

Services make this check (SDK-first). Controllers never do.

## 7. Managing the level below

- A user who holds **`roles.assign`** (or `members.manage`) counted at a scope may use it at that scope. Below it, where the level inherits, the right is counted there anyway. To use it in a scope below that does not count it (a workspace under a tenant), the user also needs **`auth.scopes.manage-below`** at the scope where the right is held (agreed with Rob in GU-105 task 9a). The same key lets them enter those scopes and see all their children in pickers.
- Built-in Admin roles hold every key, so an Admin above can always manage below, and a level can never be locked out: the level above can always repair it.
- **Trade-off:** with inheritance off, the wall is not absolute. A tenant admin cannot see inside Case 1042, but can assign themselves a role there. That is a deliberate, audited step. A level option that blocks assignment from above is possible later, but is not planned.
- Creating scopes below (for example a workspace in a tenant) is a permission held at the parent scope.

## 8. First admin

- Every level has a built-in **Admin** role. TenantAdmin becomes the Tenant level's Admin; SuperAdmin is renamed **System Admin**, the System level's Admin.
- Keycloak administration (realm and client management) stays in Keycloak and plays no part in GroundUp's permission checks.
- Whoever creates a scope is assigned that level's Admin role there automatically, as organization creation does today.

## 9. Settings

- **Values cascade down** the full chain, whatever the inheritance flags: Case 1042 → Acme West → Acme → System → default.
- **Editing** a value at scope S needs `settings.manage` counted at S (section 6). One key serves every level; there are no per-level keys.
- **The settings tree** is rooted at the current scope:
  - The chain above is shown **read-only**.
  - The current scope and its subtree are shown, and each node is editable only where the user's `settings.manage` counts.
  - Siblings and other subtrees are **hidden** (from Acme West, Acme East is not shown).
  - A System Admin roots at System.
- Example, signed in at Acme West as its Admin: System and Acme are read-only, Acme West is editable, and Case 1042 is visible but read-only unless the user also holds `settings.manage` in Case 1042.

## 9a. Access versus isolation

Two different jobs, kept apart on purpose:

- **Access** (who may do what, where) is fully scope-based: roles, policies, role assignments, memberships, permission checks, and the events and caches about them use a scope (level id plus scope id). None of them carries a `TenantId`.
- **Isolation** (whose data this is, which organization someone signs in to) stays with **Tenant, the one named level**. The framework attaches to it what no other level needs:
  - data partitioning: `ITenantEntity.TenantId` and `BaseTenantRepository` filter app data automatically;
  - sign-in: host-based tenant resolution, enterprise realms, per-tenant `ExternalUserId`, the `tid` claim;
  - onboarding: organization creation, invitations, join links, the default role;
  - cross-cutting: per-tenant rate limits, `IEvent.TenantId`.
- A tenant's scope id **is** its tenant id, so `tid` and the scope always agree; nothing is duplicated.
- Data inside a lower level (for example a case) is still filtered by its tenant. A generic "filter by the current scope" base repository (`BaseScopedRepository`, on top of the tenant filter) is a possible later story.
- An app without multi-tenancy registers no Tenant level and does not use `BaseTenantRepository`.

## 10. Data and caching

- Each assignment, role and policy row carries its level and scope, so repositories can filter by scope automatically, the way `BaseTenantRepository` filters by tenant.
- Permission results are cached per user per scope that is actually used, not per scope that exists. Version bumps on change invalidate them (as GU-103 does).
- There is one database for now. Per-workspace databases (case databases) are a later concern. If needed:
  - Action-level permission checks stay central and run in the service layer before the case database is opened.
  - Item-level security (Security module, `ResourceAccess`) lives in the case database, beside the data, so it can be joined in SQL.
  - A DbContext picks its connection from the token's scope claim.

## 11. Deliberately left out

- Policies assigned directly to users.
- Per-permission exceptions at a single scope.
- A different access mechanism per feature.
- Blocking assignment from the level above.
- Per-workspace databases.

## 12. Before GU-105 versus this model (checked November 2026; GU-105 built the right-hand column)

| Area | Today | Model |
|---|---|---|
| Assignment | `UserRole(UserId, RoleId, TenantId)` | user + role + scope |
| Membership | `UserTenant`, tenants only | user + scope, at every level |
| System | a fake tenant (`SystemTenantId`) holding SuperAdmin | an ordinary level with one scope; System Admin |
| Role level | `RoleType.Workspace` is a label only | role level limits where it is assigned |
| Owners | `Role.TenantId`, `Policy.TenantId` | any scope |
| Inheritance | tenant chain always inherits (GU-103) | per-level flag |
| Permission check | per tenant; cache `permissions:{u}:{t}` | per scope |
| Current scope | tenant claim only | optional generic scope claim + set-scope |
| Settings chain | hard-coded Tenant → System | walks the registered hierarchies |
| Settings key | `settings.manage.tenant` | `settings.manage` |
| First admin | TenantAdmin on organization creation | each level's Admin on scope creation |

Nothing has been deployed beyond the dev environment, so the change needs new migrations but no data carry-over. The dev data is deleted with a script supplied at implementation time.
