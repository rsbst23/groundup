# Tasks: Implicit Access per Scope (GU-116)

Requirements: `requirements.md`. Design: `design.md`. One task group at a time; stop for review after each.

## PR 116a: The implicit role, stored and set

- [x] 1. Data, service and API
  - [x] 1.1 `ScopeImplicitRole` entity (`GroundUp.Auth.Core`), configuration with the unique `(LevelId, ScopeId)` index, the `(ParentScopeId, LevelId)` index and the Restrict FK to roles; `AuthDbContext` set; migration `ImplicitRoles` (§1)
  - [x] 1.2 Repository (`IScopeImplicitRoleRepository`: get, upsert, delete, ids under a parent, delete for a set of scopes); `AuthErrorCodes.ScopeHasNoParent`
  - [x] 1.3 `IScopeAccessService` get and set (§2): entry check, refusals (no parent below System, not visible, not assignable, built in), the right through `RoleGrantPolicy`, idempotent set, cache version bump, `ImplicitRoleSet` and `ImplicitRoleCleared` events
  - [x] 1.4 `GET` and `PUT /api/scopes/{levelKey}/{scopeId}/implicit-role` (`ScopesController`)
  - [x] 1.5 Role usage counts implicit rows (`RoleUsageDto.ImplicitScopes`, `409 ROLE_IN_USE`); `OnScopeDeletedAsync` removes the rows of the deleted subtree (§6)
  - [x] 1.6 Tests: `ScopeAccessApiTests` on the host's teams (get, set, clear, every refusal including a top-level organization and System, idempotent set, events); role delete refused while used; team delete removes the row; unit tests of the service's order of checks
  - [x] 1.7 All suites; commit; PR info
  - _Requirements: 1_

## PR 116b: The permission check

- [x] 2. Implicit grants in the check, and grants to implicit-only people
  - [x] 2.1 `ImplicitCandidate` and the candidate builder in `PermissionService` (each counted scope with a parent, and the parent's counted scopes) (§3)
  - [x] 2.2 `GetScopedGrantsAsync` as one `UNION ALL` query: the explicit part unchanged, the implicit part with the qualification predicates; `ScopedGrantDto.ImplicitFromScopeId`
  - [x] 2.3 The effective permissions report and `GET /api/members/{userId}/permissions`: `source` and `implicitFrom`
  - [x] 2.4 `UserRoleService`: a grant to an implicit-only person creates their membership, or reactivates an ended one, in the grant's transaction; removal reports `keepsImplicitRole` (§5)
  - [x] 2.5 Tests: `ImplicitAccessTests` with the worked example as teams (every row and bullet, the Deny, no chaining, next-request changes, removing Bob from the organization, a role with no policies still lets people enter); grant and removal tests; `PermissionQueryCountTests` for a team with an implicit role (cold, warm) with the existing numbers unchanged; unit tests of the evaluator and the candidate builder
  - [x] 2.6 All suites; commit; PR info
  - _Requirements: 2, 3, 5_

## PR 116c: Listing the scopes a person can open

- [x] 3. Children list paged in the database
  - [x] 3.1 `IScopeHierarchy.GetChildrenAsync(…, onlyScopeIds)`; Tenant, FlatTenant, System, the host's `TeamScopeHierarchy` and Project Tracker's `WorkspaceScopeHierarchy` follow (§4)
  - [x] 3.2 `ScopeDirectoryService.ListChildrenAsync`: member children plus implicit children when the person qualifies at the parent, one page from the hierarchy
  - [x] 3.3 Tests: the children list and the search for each person of the worked example; `ScopeListingQueryCountTests` with 10,000 teams (some private, some with a role) in a fixed number of queries, searched and paged; the tree shows them when the parent is expanded
  - [x] 3.4 All suites; commit; PR info
  - _Requirements: 4_

## PR 116d: Project Tracker and the manual guide

- [x] 4. The Access page, the permissions source, e2e
  - [x] 4.1 `api/scopeAccess.ts` (zod schemas, query keys; a change invalidates the session, tree and children queries)
  - [x] 4.2 The Access page (`s.$scope/access.tsx`) and its navigation item for scopes whose parent is not System; read-only without `auth.roles.assign`; web unit tests
  - [x] 4.3 The member's permissions page shows "from Members of {parent}"; the members page's message when a removed person keeps the implicit role
  - [x] 4.4 E2E `implicit-access.spec.ts`
  - [x] 4.5 All suites, e2e included; commit
  - _Requirements: 6.1, 6.2, 6.4_
- [ ] 5. The manual testing guide and docs
  - [ ] 5.1 TESTING.md, a new part written as a walkthrough for someone new to these ideas: a short "what this is" (explicit members, the implicit role, Private, Limited, Open in Jira's words), then the worked example step by step in the app. Each step says what to do, what you should see, and why (which rule it shows). It covers: setting up Acme, three workspaces and four people; checking each person's view; the Deny; granting Cat a role; making Beta private; removing Bob. It ends with a table of what each person sees, to compare with the app.
  - [ ] 5.2 ARCHITECTURE.md's Scoped Access section: implicit roles (who holds them, the check, listings, removal, the limits)
  - [ ] 5.3 All suites; commit; PR info
  - _Requirements: 6.3, 7.3, 7.4_

## After GU-116

- Rob walks through the guide; anything unclear or surprising becomes a fix before GU-117.
- Jira: GU-116 Done; then GU-117.
