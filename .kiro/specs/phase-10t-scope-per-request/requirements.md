# Requirements: Scope per Request (GU-112)

## Context

The session token carries the current tenant (`tid`) and scope (`scp`). In the browser it lives in one HttpOnly cookie that every tab shares, so switching scope in one tab moves the others: a tab still showing Case A acts on Case B. Discover users need both cases side by side: Portal Users across cases of their organization, portal administrators across organizations.

What exists (checked):
- `JwtTenantResolutionMiddleware` sets `TenantContext` from `tid`; `JwtCurrentScope` reads `scp`; `JwtTenantContext` (an alternative registration) reads `tid` itself.
- `JwtAuthenticationMiddleware` checks revocation for the token's `tid`. `TokenRefreshMiddleware` refreshes with the token's tenant policy. `HostTokenReconciliationMiddleware` compares a subdomain host with the tenant. `AuthController` (`/auth/me`, refresh) reads `tid` and `scp`.
- Everything else (repositories, services, settings, permission checks, the scope chain) reads `ITenantContext` or `ICurrentScope`.
- One signing key for every tenant (per-tenant keys are an unused seam).
- An organization's maximum session length is checked when a token is issued or refreshed.
- The web app's routes have no scope in them; the picker calls `set-scope`.

## Decisions (with Rob)

| # | Decision |
|---|---|
| D1 | The token is the identity (who, when signed in). `tid` and `scp` stay as **defaults** (SDK, bearer, simple apps, where a new tab lands). |
| D2 | Each request may name its scope in a header, `X-GroundUp-Scope: {levelKey}:{scopeId}`. The server checks it on every request and sets the current scope and the tenant from it. |
| D3 | Both kinds of side-by-side use: several scopes of one organization, and scopes of different organizations. |
| D4 | **Enterprise organizations** (own Keycloak realm and subdomain) stay separate sign-ins. |
| D5 | The web app puts the scope in a **path prefix**: `/s/{levelKey}:{scopeId}/members`. Ids only, no names. |
| D6 | A tab without a scope uses the token's default and puts it in the URL at once. |
| D7 | `set-scope` and `set-tenant` stay; they change the token's default (where a new tab lands). The picker changes the tab's URL only. |
| D8 | The request's organization's **maximum session length** is checked against the token's `auth_time` when it differs from the token's tenant (cached settings; no new cache). |
| D9 | **Security**: a scope the caller cannot enter is 404; one resolution point; nothing else reads `tid` or `scp` (architecture test); `Referrer-Policy: same-origin`; CORS stays strict; the CSRF token stays. |

## Requirements

### Requirement 1: The request's scope (PR 1)

1. A request may carry `X-GroundUp-Scope: {levelKey}:{scopeId}`. A malformed value is `400`.
2. When present, the server:
   - looks up the scope's chain (`IScopeChainService`); an unknown scope is `404`;
   - checks the caller may enter it (`ScopeEntryRule`: System Admin, Active member, a role counted there, or manage-below above); otherwise `404` (D9: not `403`, so the scope's existence is not confirmed);
   - takes the scope's organization (the chain's owning tenant; none for System and scopes outside any tenant);
   - sets `ICurrentScope` to the scope and `ITenantContext` to its organization (`Guid.Empty` when it has none).
3. When absent, the token's `scp` and `tid` apply, as today.
4. One middleware does this, after authentication and before anything that reads the scope or tenant. `JwtCurrentScope` and `TenantContext` read what it resolved; `JwtTenantContext` is removed (or reads the resolved context).
5. The entry decision is cached per user and scope (short lifetime) and evicted with the permission cache when the user's access changes (`ScopeAccessRevoker`).
6. Requests that do not need a user (anonymous endpoints) ignore the header.

### Requirement 2: Checks for the request's organization (PR 1)

1. **Revocation**: a token issued before a revocation cutoff for the user and the request's organization is refused (`401`), as for the token's own tenant today.
2. **Session lifetime** (D8): when the request's organization differs from the token's tenant, a token whose `auth_time` is past that organization's maximum session length is refused with `REAUTH_REQUIRED`.
3. **Subdomain hosts**: on a tenant's subdomain, a header naming a scope of another organization is refused (`403`, as the host check does today).
4. **Enterprise organizations** (D4): a scope of an enterprise organization is refused unless the token was issued by its realm (the host check covers the subdomain; the token's identity provider covers the rest).
5. The token refresh stays on the token's own tenant.

### Requirement 3: Endpoints that describe the session (PR 1)

1. `GET /auth/me` describes the request's scope (`scope`, `tenantId`, the permissions there), so each tab sees its own. `isSystemAdmin`, identity and token times are unchanged.
2. `GET /api/scopes/tree` marks the request's scope as current.
3. `set-scope`, `set-tenant` and refresh keep working on the token (D7).

### Requirement 4: Guard rails (PR 1)

1. An architecture test fails when code outside the resolution point and the token issuance reads the `tid` or `scp` claims.
2. `Referrer-Policy: same-origin` on the app's responses (the sample; documented for consuming apps).
3. CORS configuration unchanged; the header is a non-simple header, so a cross-site request needs a preflight the app does not allow.

### Requirement 5: The web app (PR 2)

1. Pages that show scope data live under `/s/{levelKey}:{scopeId}/...`: home, members (and permissions), invitations, join links, roles, policies, settings, data, System members. Sign-in, session, setup, invitation and join-link acceptance, mailbox and diagnostics stay outside.
2. The API client sends `X-GroundUp-Scope` from the route on every call made by a scoped page.
3. The old unscoped paths are removed (green field, agreed with Rob). The app's root (`/`) opens the token's default scope, `/s/{default}/` (D6). A scope the user cannot enter shows "You can't open this" with a link to their default scope.
4. The top bar's path and the picker navigate this tab to `/s/{scope}/...` (same page when it exists at the new scope, else home); Ctrl-click or middle-click opens a new tab.
5. Query keys include the scope, so tabs and scopes never share cached data; switching the URL's scope does not reset other tabs.
6. Leaving the token's default alone: no `set-scope` call from the picker. The Session page keeps a "Make this my default" action (`set-scope`).

### Requirement 6: Tests and docs (PR 1 to 3)

1. Unit: header parsing; the resolution (header, fallback, unknown, not allowed, System, outside any tenant); the lifetime check; the cache eviction.
2. Integration (Postgres): two scopes of one organization in two requests with one token; two organizations with one token; a scope the caller cannot enter is 404; access removal applies on the next request; revocation for the request's organization; the subdomain rule; `/auth/me` per header; the architecture test.
3. Web: the route prefix, the header on calls, query keys per scope, the root opening the default scope.
4. Playwright (PR 3): two tabs of one person in two workspaces of one organization, then in two organizations; an action in one tab does not change the other; a shared link to a scope the other person cannot enter.
5. Docs: ARCHITECTURE.md (scope per request, the resolution point, security), TESTING.md part, BUILD_PHASES.md.
