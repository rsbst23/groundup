# Tasks: Scope per Request (GU-112)

Requirements and design approved by Rob. One task group per review; a PR at each PR boundary.

## PR 1: Server

- [x] 1. Resolver
  - [x] 1.1 `RequestScope` (scoped: scope, from header) and `IRequestScopeResolver` / `RequestScopeResolver` in Auth.Services: parse, level, chain, entry rule (cached with the user's permission version), organization, error results (`INVALID_SCOPE` 400, `SCOPE_NOT_FOUND` 404)
  - [x] 1.2 Checks for another organization: enterprise organization or enterprise token (401 `REAUTH_REQUIRED`), revocation for (user, organization), maximum session length against `auth_time`
  - [x] 1.3 Unit tests (design §6, resolver part)
  - Also: the entry cache key carries the versions of the scopes on the chain as well as the user's, so a role or policy change above the scope also checks again
  - _Requirements: 1.1, 1.2, 1.5, 2.1, 2.2, 2.4_
- [ ] 2. Middleware and readers
  - [ ] 2.1 `RequestScopeResolutionMiddleware` replaces `JwtTenantResolutionMiddleware`: token defaults, header paths (§1.4), failure responses, log scope (`ScopeKey`, `TenantId`)
  - [ ] 2.2 `JwtCurrentScope` reads `RequestScope` first; `JwtTenantContext` removed; `HostTokenReconciliationMiddleware` header mismatch 403; `GET /auth/me` from the resolved values; `GET /api/scopes/tree` current from the request
  - [ ] 2.3 `UseGroundUpSecurityHeaders()` (`Referrer-Policy: same-origin`) in GroundUp.Api, called by the sample; Swagger header parameter
  - [ ] 2.4 Claim-read architecture test with its allowlist
  - [ ] 2.5 Integration tests (design §6, sample host); all suites; ARCHITECTURE.md; commit; PR 1 info
  - _Requirements: 1.3, 1.4, 1.6, 2.3, 2.5, 3, 4_

## PR 2: Web app

- [ ] 3. Routes and the request scope
  - [ ] 3.1 `api/requestScope.ts`; `apiFetch` adds the header (not on `/auth/*` but `/auth/me`, nor `/setup/*`)
  - [ ] 3.2 `routes/s.$scope.tsx` layout (`beforeLoad`: shape, set, reset queries on change; `errorComponent` "You can't open this"); scoped pages moved under `routes/s.$scope/`; the old page routes removed; the root redirects to the default scope; `useSession` per request scope
  - [ ] 3.3 `scopedLink` / `ScopedLink`; nav menu, links and `navigate` calls moved to it
  - _Requirements: 5.1, 5.2, 5.3, 5.5_
- [ ] 4. Navigation and checks
  - [ ] 4.1 Top bar path and picker rows as real links (this tab; Ctrl-click a new tab), same page or its list at the new scope; no `set-scope`; New workspace navigates to the new scope
  - [ ] 4.2 Session page: **Make this my default**
  - [ ] 4.3 Web tests; `tsc`, lint, test, build; the existing Playwright Part 7 updated to the new URLs and passing; commit; PR 2 info
  - _Requirements: 5.4, 5.6, 6.3_

## PR 3: Playwright and docs

- [ ] 5. Two tabs
  - [ ] 5.1 Playwright spec: Alice with Case A and Case B in two tabs; Sam with two organizations in two tabs; Bob opening a link to a workspace he is not in
  - [ ] 5.2 TESTING.md part; BUILD_PHASES verification; all suites and Playwright; commit; PR 3 info
  - _Requirements: 6.4, 6.5_

## After GU-112

- GU-91 resumes (settings), on the per-request scope.
