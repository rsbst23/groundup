# Design: Scope per Request (GU-112)

Requirements: `requirements.md` (approved by Rob). Builds on GU-105 (`ScopeEntryRule`, `IScopeChainService`, `ICurrentScope`, `PermissionCacheVersions`).

## 1. Server: one resolution point

### 1.1 Middleware order (today → after)

```
HostTenantResolution → JwtAuthentication → TokenRefresh → JwtTenantResolution → HostTokenReconciliation → Csrf
HostTenantResolution → JwtAuthentication → TokenRefresh → RequestScopeResolution → HostTokenReconciliation → Csrf
```

`RequestScopeResolutionMiddleware` (Auth.Api) replaces `JwtTenantResolutionMiddleware`. It is the only place that turns the request into a current scope and tenant:

1. Not authenticated, or the subject is not a GroundUp user (a pending-selection identity-provider token): set nothing beyond today (the token's `tid`, if any), ignore the header.
2. No `X-GroundUp-Scope`, or a path the header does not apply to (§1.4): the token's defaults. `TenantContext.TenantId` = `tid` (as today); `RequestScope` = the token's `scp` if present.
3. With the header: `IRequestScopeResolver.ResolveAsync(userId, headerValue, token)` (§1.2). On success it sets `RequestScope.Scope` and `TenantContext.TenantId` (the scope's organization, `Guid.Empty` when none). On failure it writes the response and stops (§1.3).

### 1.2 `IRequestScopeResolver` (Auth.Services, public)

```csharp
Task<RequestScopeResult> ResolveAsync(Guid userId, string headerValue, TokenFacts token, CancellationToken ct);
// TokenFacts: TenantId (tid or null), IssuedAt (iat), AuthTime (auth_time)
// RequestScopeResult: Scope (ScopeRef), TenantId (Guid), or Error (status, errorCode, message)
```

Steps:
1. Parse `{levelKey}:{scopeId}` (`ScopeClaim.TryParse`). Malformed → `400` `INVALID_SCOPE`.
2. Level by key (`IScopeLevelRegistry`); chain (`IScopeChainService`, cached 15 min). Unknown level or scope → `404` `SCOPE_NOT_FOUND`.
3. Entry (`ScopeEntryRule.CanEnterAsync`), cached (§1.5). Not allowed → `404` `SCOPE_NOT_FOUND` (same answer as unknown, D9).
4. Organization = `chain.OwningTenant` (null for System and scopes outside any tenant).
5. When the organization differs from the token's `tid` (§2):
   - enterprise organization → `401` `REAUTH_REQUIRED`;
   - token from an enterprise organization → `401` `REAUTH_REQUIRED` (an enterprise sign-in is good for that organization only);
   - revoked for (user, organization) → `401`;
   - past the organization's maximum session length → `401` `REAUTH_REQUIRED`.
6. Success: the scope and the organization.

`ScopeEntryRule` stays internal; the resolver wraps it.

### 1.3 Failure responses

The same JSON shape as the other auth middleware (`{ error, errorCode }` with the correlation id). The web app treats `404` `SCOPE_NOT_FOUND` from `/auth/me` as "You can't open this".

### 1.4 Where the header applies

All authenticated requests, except `/auth/*` other than `GET /auth/me`, and `/setup/*`. So sign-out, refresh, set-scope and set-tenant always work on the token, even from a page whose scope the user has just lost. `/auth/me` uses it so each tab sees its own session.

### 1.5 The entry cache

`IMemoryCache`, key `scope-entry:{userId}:{levelId}:{scopeId}:v{userVersion}`, 2 minutes, only positive answers. `userVersion` is the user's `PermissionCacheVersions` value, which `ScopeAccessRevoker` and the role and membership handlers already bump on every access change. So a removal applies on the next request (D9) without a new eviction path. Several instances: per process, like every other cache today (documented; GroundUp.Caching later).

### 1.6 Readers of the resolved values

- `RequestScope` (new, scoped, Auth.Services): `ScopeRef? Scope`, `bool FromHeader`.
- `JwtCurrentScope.GetAsync`: `RequestScope.Scope` when set, else today's claim logic (unchanged, for `scp`), else the tenant fallback.
- `TenantContext.TenantId`: set by the middleware as today.
- `JwtTenantContext` (reads `tid` itself): removed; `AddGroundUpAuth` already registers `TenantContext`. Apps that registered it explicitly get a compile error pointing to `TenantContext` (noted in ARCHITECTURE.md).
- `HostTokenReconciliationMiddleware`: compares the host's tenant with `TenantContext` (the resolved tenant), as today. Its "switch tenant" answer (`409 TENANT_SWITCH_REQUIRED`) stays for the token case; with the header, a mismatch is `403` (Requirement 2.3).
- `GET /auth/me`: `tenantId`, `scope` and the permissions come from the resolved values; roles stay the token's.

### 1.7 Not changed

Token issuance (`TokenService`, `AuthSessionService`), `set-scope`, `set-tenant`, refresh and sliding refresh (`TokenRefreshMiddleware`, the token's own tenant), the revocation check of the token's own `tid` (`JwtAuthenticationMiddleware`), CSRF, services, repositories, the SDK path (`FixedCurrentScope`).

## 2. The checks for another organization

| Check | Source | Cost |
|---|---|---|
| Enterprise organization | the chain's owning tenant row (`RealmName`), read with the tenant hierarchy, cached | memory |
| Revoked | `ITokenRevocationStore.IsRevokedAsync(user, org, iat)` | memory (in-process store) |
| Session length | `ISessionPolicyProvider.GetPolicyForTenantAsync(org)` vs `auth_time` (settings cache) | memory |

Only when the request's organization differs from the token's `tid`; otherwise the token's own checks already covered it.

## 3. Security

- 404 for unknown and not allowed alike; ids are not secrets.
- `Referrer-Policy: same-origin`: `UseGroundUpSecurityHeaders()` in GroundUp.Api adds it (the sample calls it); documented for apps.
- `X-GroundUp-Scope` is not a CORS-safelisted header, so a cross-site request needs a preflight; the sample allows no other origins. ARCHITECTURE.md warns against `AllowAnyOrigin` with credentials.
- Architecture test (`tests/GroundUp.Tests.Unit/Architecture/ClaimReadRulesTests.cs`): scans `src/**/*.cs` for reads of the `tid` and `scp` claims (`"tid"`, `TenantIdClaimType`, `ScopeClaim.Type` in `FindFirst`/`FindAll`) and fails outside an allowlist (token issuance only writes the claims, so it needs no entry; a stale entry also fails): `JwtAuthenticationMiddleware` (the token's own revocation), `TokenRefreshMiddleware`, `RequestScopeResolutionMiddleware`, `JwtCurrentScope` (the `scp` default), `AuthController` (refresh and set-scope, token-based). Each entry says why.

## 4. Web app

### 4.1 Routes

```
routes/
  s.$scope.tsx                      layout: parses the scope, sets the request scope, checks it
  s.$scope/index.tsx                home
  s.$scope/members.tsx              ... every scoped page moves here (Requirement 5.1)
  index.tsx                         the root: redirects to /s/{default scope}/ (signed out: the Session page)
  session.tsx, wizard.tsx, invite.$token.tsx, join.$token.tsx, mailbox.tsx, diagnostics.tsx   unscoped
```

`$scope` is `{levelKey}:{scopeId}`. The old unscoped page routes are removed, not redirected (green field, agreed with Rob). The root's `beforeLoad` reads `/auth/me` without the header and redirects to its scope.

### 4.2 The request scope in the client

- `api/requestScope.ts`: the tab's scope in a module variable (`get`, `set`); a tab is its own JavaScript context, so tabs never share it.
- `apiFetch` adds `X-GroundUp-Scope` when a scope is set and the path is not `/auth/*` (except `/auth/me`) or `/setup/*` (the server rule, §1.4).
- `s.$scope.tsx` `beforeLoad`: validate the param's shape (else redirect home); when it differs from the current request scope, set it and reset every query but the session list (as a tenant switch does today), then refetch `/auth/me`. Its `errorComponent` shows "You can't open this" for `404 SCOPE_NOT_FOUND`, with a link to the default scope.
- Query keys: each tab has its own query client, so tabs never share data. Within a tab the reset above clears the old scope's data; keys that carry `tenantId` today keep it (Requirement 5.5 holds without changing every key).
- `useSession`: `/auth/me` per request scope (key `['session', scopeKey]`).

### 4.3 Navigation

- Links: a helper `scopedLink(to)` (and `<ScopedLink>`) prefixes `/s/$scope`. Existing `RouterLink`, `navigate` and `NavMenu` calls move to it.
- Top bar path and the picker: rows become real links (`href` to `/s/{scope}/<same page or home>`), so Ctrl-click and middle-click open a new tab; a plain click navigates this tab. No `set-scope` call.
- "Same page": the current route under the new scope; detail pages (a role, a policy, a member's permissions) go to their list instead, since the id belongs to the old scope.
- Session page: **Make this my default** (`set-scope` with the tab's scope).

## 5. Gap check (requirements + design)

| # | Gap | Resolution |
|---|---|---|
| G1 | Sign-out or refresh from a scope the user just lost would fail on the header | §1.4: the header is ignored on `/auth/*` except `/auth/me` |
| G2 | A System (tenantless) token naming a tenant's scope | Allowed when the entry rule allows (System Admin, a System role with manage-below); the organization's checks (§2) apply |
| G3 | Pending-selection tokens (identity provider, no GroundUp user) | §1.1 step 1: header ignored |
| G4 | In-process event handlers and services in the same request | Same DI scope, so they see the resolved context |
| G5 | Background jobs | Unchanged: they set `FixedCurrentScope` / `SystemTenantContext` |
| G6 | Rate limiting per tenant | Reads `ITenantContext`, so it follows the resolved tenant |
| G7 | Logs | The middleware adds `ScopeKey` and `TenantId` to the log scope, so entries show which scope a request ran in |
| G8 | Swagger | An optional `X-GroundUp-Scope` header parameter on every operation (operation filter) |
| G9 | A detail URL shared to someone whose scope differs | The id is checked by the page's API call at the URL's scope; not allowed → 404 page |
| G10 | Several instances | Entry cache per process; removal applies on the instance that saw it at once, elsewhere within 2 minutes (documented with the other caches) |

## 6. Tests

- **Unit**: header parsing; resolver (unknown, not allowed, System, outside any tenant, another organization: enterprise, revoked, past length, same organization skips the checks); cache key includes the user version; the claim-read architecture test.
- **Integration** (sample host): one token, two requests with two workspaces of one organization (members lists differ); two organizations; not allowed and unknown both `404` with the same body; access removed → the next request `404`; another organization's revocation cutoff; subdomain mismatch `403`; `/auth/*` ignores the header; `/auth/me` per header.
- **Web**: the header on calls and not on `/auth/*`; the root redirect; `scopedLink`; reset on scope change.
- **Playwright** (PR 3): Alice in two tabs, Case A and Case B: members differ, an action in one leaves the other; Sam (System Admin) with two organizations in two tabs; Bob opening a link to a workspace he is not in sees "You can't open this".

## 7. PRs

1. **Server** (§1 to §3, server tests, ARCHITECTURE.md).
2. **Web app** (§4, web tests).
3. **Playwright and docs** (TESTING.md part, e2e spec, BUILD_PHASES verification).
