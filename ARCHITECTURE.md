# GroundUp — Architecture

GroundUp is a modular, enterprise-grade foundational framework for .NET 8+ distributed as NuGet packages. It is **not** an application — it provides building blocks that applications consume. A consuming app references only the GroundUp packages it needs, wires them up in `Program.cs`, and gets CRUD, filtering, paging, multi-tenancy, auth, and more out of the box.

## Project Naming Convention

Only the API layer project uses `.Api` in its name (`GroundUp.Api`). All other projects use `GroundUp.*` without `.Api`, because they work equally well in SDK-only scenarios where no API/HTTP layer is present.

## Project Structure

```
groundup.sln
├── src/
│   ├── GroundUp.Core                 # Shared types: entities, DTOs, interfaces, enums, OperationResult
│   ├── GroundUp.Events               # Event abstractions and in-process event bus
│   ├── GroundUp.Data.Abstractions    # Repository and data access interfaces
│   ├── GroundUp.Repositories         # Base repository implementations (CRUD, filtering, paging)
│   ├── GroundUp.Data.Postgres        # Postgres-specific EF Core setup (DbContext, interceptors)
│   ├── GroundUp.Services             # Base service layer (validation, events, OperationResult)
│   ├── GroundUp.Api                  # Base controllers, middleware, API infrastructure
│   └── GroundUp.Observability        # Optional: Serilog, request logging, OpenTelemetry, OTLP export
├── apps/
│   └── ProjectTracker/                  # Project Tracker, an application built on GroundUp (GU-114)
│       ├── ProjectTracker.Api           # Its API: entities, services, controllers, Program.cs
│       ├── ProjectTracker.Web           # Its web app (React, Vite)
│       ├── ProjectTracker.Tests.Unit
│       ├── ProjectTracker.Tests.Integration
│       ├── docker-compose*.yml          # Its dev stack: Postgres, Keycloak, Mailpit, the Aspire Dashboard
│       └── keycloak/                    # Its dev realm (realm.json)
└── tests/
    ├── GroundUp.Tests.Unit           # Unit tests (xUnit + NSubstitute + FsCheck)
    ├── GroundUp.Tests.Integration    # Integration tests (xUnit + Testcontainers), run on the host below
    └── GroundUp.Tests.Host           # The framework's own test host (never packed)
```

`src/` also holds two test helper packages for applications' tests: `GroundUp.Tests.Common` and `GroundUp.Auth.Tests.Common`. The framework knows no application concept: no project under `src/` or `tests/` references one under `apps/` (LayerRulesTests checks it).

## Projects

### GroundUp.Core

Foundational types shared by every layer in the framework. This project has **zero project references** — it is the leaf of the dependency graph. Its only NuGet dependency is Microsoft.Extensions.Logging.Abstractions (GU-123: `BackgroundRun` opens a log scope). Contains:

- `BaseEntity` — abstract base with Guid ID for all entities
- Opt-in interfaces: `IAuditable`, `ISoftDeletable`, `ITenantEntity`
- Context abstractions: `ICurrentUser`, `ITenantContext`, `ICorrelationContext`
- Diagnostics: `GroundUpTelemetry` (activity source, tag and log property names), `BackgroundRun`, `RequestLogContext`
- `OperationResult<T>` — the single result type for all service/repository returns
- `PaginationParams`, `FilterParams`, `PaginatedData<T>` — query parameter types
- `ErrorCodes` — standardized error code constants
- Exception hierarchy: `GroundUpException`, `NotFoundException`

### GroundUp.Events

Event abstractions (`IEvent`, `IEventBus`, `IEventHandler<T>`) and the in-process event bus implementation. Enables loose coupling between modules via domain events. Depends only on Core.

### GroundUp.Data.Abstractions

Repository and data access interfaces (`IBaseRepository<T>`, `IUnitOfWork`, `IDataSeeder`). This layer keeps the service layer database-agnostic — services depend on these interfaces, not on EF Core or Postgres directly. Depends only on Core.

### GroundUp.Repositories

Base repository implementations with generic CRUD, filtering (via `FilterParams`), sorting, paging, and soft delete support. The list pipeline is also a public extension (`QueryableListExtensions.ToPagedListAsync`) for repositories that build their own base query. Database-agnostic — works against an EF Core `DbContext` but contains no provider-specific code. Depends on Core, Data.Abstractions, and Events.

### GroundUp.Data.Postgres

Postgres-specific EF Core setup:

- `GroundUpDbContext` base class
- SaveChanges interceptors for `IAuditable` fields and `ISoftDeletable` soft delete conversion
- Global query filters for soft-deleted entities
- UUID v7 default value generation
- Postgres-specific error detection (constraint violation codes)
- Migration support: at startup, before traffic, `MigrationStartupHostedService` applies every registered `IDatabaseMigrator` (the app's context, and each module's own context: auth, audit), then `DataSeederRunner` runs the seeders, in that order (GU-104). Call `AddGroundUpPostgres` before `AddGroundUpBootstrap`, whose setup-token check reads the migrated tables. Several instances starting at once each migrate; EF Core 9 and later lock the database for it (GU-159). Auth and the app share `__EFMigrationsHistory`: create migrations one at a time, as two made in the same second share an id there and one is skipped

This is the **only** project that contains provider-specific code. Depends on Core, Data.Abstractions, Repositories, plus EF Core and Npgsql NuGet packages.

### GroundUp.Services

Base service layer with FluentValidation pipeline, domain event publishing via `IEventBus`, and `OperationResult<T>` wrapping. This is the **business logic and security boundary** — all authorization checks happen here, not in controllers. Services work identically whether called from a controller (API) or directly (SDK). Depends on Core, Data.Abstractions, Events, plus FluentValidation.

### GroundUp.Api

Base controllers, middleware (exception handling, correlation ID), health checks, and API infrastructure. This is a **class library, not a web project** — it provides reusable HTTP adapter components that a consuming web application references. Controllers are thin — zero business logic, zero security checks. They convert `OperationResult<T>` to `ActionResult`. Depends on Core and Services. It includes the settings admin endpoints (`/api/setting-definitions`, `/api/setting-groups`, `/api/setting-levels`, namespace `GroundUp.Api.Controllers.Settings`); an application gets them by registering `ISettingsAdminService`.

### GroundUp.Observability

Optional logging and telemetry (GU-123): `builder.AddGroundUpObservability()` sets up Serilog under `ILogger<T>` and OpenTelemetry traces and metrics; `app.UseGroundUpRequestLogging()` writes one line per request. It is the only project that references Serilog or an OpenTelemetry exporter (`LayerRulesTests`), so replacing Serilog is a change here only. See **Logs and Traces** below. Depends on Core.

### ProjectTracker.Api

Project Tracker's API (GU-114), an ASP.NET Core application built on all framework modules. It is the reference for how applications use GroundUp. Its migrations (`Data/Migrations`) and its dev names (database `project_tracker`, realm `project-tracker`) are its own. Its data is projects (the scopes of its Project level, with their keys and old keys, GU-113) and issues (GU-92): tenant-scoped, audited and soft-deleted, with a number per project that is allocated in one transaction (`ExecuteUpdate` on the project's counter) and never given again, and checked by its own service at the issue's project. The earlier sample data (customers, orders, to-do items) is gone; the framework's tests keep their own entities on the test host.

### ProjectTracker.Web

A React app (`apps/ProjectTracker/ProjectTracker.Web`: Vite, TypeScript, MUI, TanStack Query and Router) for calling and testing the sample API from a browser. Its dev server proxies the API paths with the Host kept, so cookies, CSRF and the Keycloak redirects behave as for a deployed client. Development only; not in the solution and never packed. See its README for the conventions and TESTING.md for the manual tests. Every API call goes through `apiFetch` (`src/api/client.ts`: CSRF, correlation ID, errors, the Requests panel). Data from the API lives in TanStack Query (one cache; changes invalidate the affected queries, and a tenant switch clears all tenant data); client-only state shared across pages, when needed, goes in Zustand. In Development the sample API keeps invitation emails in a dev mailbox (`GET /api/dev/invitation-emails`, the Mailbox page) and seeds `auth.invitations.accept-url` with the web app's accept page.

### GroundUp.Tests.Unit

Unit tests using xUnit, NSubstitute for mocking, FluentAssertions for readable assertions, and FsCheck for property-based testing.

### GroundUp.Tests.Integration

Integration tests using xUnit, Testcontainers for real Postgres instances (never EF InMemory), and the ASP.NET Core test host. They run on `GroundUp.Tests.Host` (`HostDbContext`, the `TestItem` entity with every data type, and a `team` level under Tenant), never on an application.

### Testing an application

An application's integration tests derive a factory from `GroundUpWebApplicationFactory<TProgram, TContext>` (`GroundUp.Tests.Common`), or from `GroundUpAuthWebApplicationFactory<TProgram, TContext>` (`GroundUp.Auth.Tests.Common`) when they sign users in. The auth factory runs the application on a Testcontainers Postgres with its DbContext and `AuthDbContext` migrated, replaces the identity provider with mocks and issues test tokens, so the tests need no Keycloak. `ProjectTracker.Tests.Integration` shows both.

## Dependency Graph

```
GroundUp.Api → Services, Core
GroundUp.Services → Data.Abstractions, Events, Core
GroundUp.Repositories → Data.Abstractions, Events, Core
GroundUp.Data.Postgres → Repositories, Data.Abstractions, Core
GroundUp.Data.Abstractions → Core
GroundUp.Events → Core
GroundUp.Observability → Core
GroundUp.Core → (nothing)
```

**Hard rules:**
- Dependencies flow strictly downward. No upward or circular references.
- Core has zero dependencies — on anything.
- Provider-specific code (Postgres error codes, connection setup) lives only in Data.Postgres.
- Cross-module communication goes through service interfaces, never through direct repository access.
- Services MAY depend on other modules' service interfaces for cross-module orchestration.

## Layering Rules

| Layer | Responsibility | Never does |
|-------|---------------|------------|
| **API** (GroundUp.Api) | HTTP adapters, middleware, ActionResult conversion | Business logic, security checks, direct repository access |
| **Services** (GroundUp.Services) | Business logic, validation, authorization, event publishing | Access HttpContext, contain provider-specific code |
| **Repositories** (GroundUp.Repositories) | Data access, filtering, paging, soft delete | Contain business logic, provider-specific code |
| **Data** (GroundUp.Data.Postgres) | EF Core setup, interceptors, migrations | Contain business logic, be referenced by Services |
| **Core** (GroundUp.Core) | Shared types, interfaces, DTOs | Depend on any other project |

Module projects follow the same table (`GroundUp.Auth.Api`, `GroundUp.Auth.Services`, `GroundUp.Auth.Repositories`, `GroundUp.Auth.Data.Postgres`). The checked rules:

| Project kind | Must not use |
|---|---|
| `*.Api` | `*.Data.Abstractions` (repository interfaces), `*.Data.Postgres`, EF Core, Npgsql |
| `*.Services` | `*.Data.Postgres`, EF Core, Npgsql |
| `*.Repositories` | `*.Data.Postgres`, Npgsql (provider-specific code such as unique-violation detection goes through `IUniqueConstraintDetector`) |
| `GroundUp.Core` | any other GroundUp project |
| `GroundUp.Events` | any GroundUp project except Core |

There are no exceptions (since GU-82). Services that need query shapes the generic `IBaseRepository` does not fit (settings resolution, bootstrap state, the setup transaction log) use dedicated repositories: interfaces in `GroundUp.Data.Abstractions` (`ISettingsRepository`, `ISettingsAdminRepository`, `IBootstrapStateRepository`, `ISetupTransactionLogRepository`, `IDatabaseMigrator`), implementations in `GroundUp.Repositories` (or the provider for the migrator), registered by the provider's `AddGroundUpPostgres`. A new provider (for example `Data.SqlServer`) registers the same interfaces and its own `IUniqueConstraintDetector`.

## Key Design Decisions

1. **Framework, not application.** GroundUp produces NuGet packages. It never runs on its own — a consuming application wires up the modules it needs.

2. **SDK-first.** All business logic and security enforcement lives in the service layer. Services work identically whether called from a REST controller or directly as an SDK. Controllers are disposable HTTP adapters.

3. **Multi-tenancy at the repository layer.** `BaseTenantRepository` automatically filters all queries by the current tenant (from `ITenantContext`). Tenant isolation is enforced transparently — consuming code doesn't need to remember to filter. Access (who may do what) is a separate question, answered at scopes: see **Scoped Access** below.

4. **OperationResult, not exceptions.** Business logic errors return `OperationResult.Fail(...)` instead of throwing exceptions. Exceptions are reserved for infrastructure/cross-cutting errors (e.g., `NotFoundException` for missing entities, mapped to HTTP status codes by middleware). Validation failures name their fields: see **Errors and Field Errors** below.

5. **Opt-in behaviors.** Audit fields (`IAuditable`), soft delete (`ISoftDeletable`), and tenant scoping (`ITenantEntity`) are interfaces that entities implement to opt in. Nothing is forced on all entities.

6. **Strict layering, enforced by tests.** Project references alone do not stop a layer from reaching too far: an API project sees repository interfaces through its reference to the services project. `LayerRulesTests` (unit tests, `tests/GroundUp.Tests.Unit/Architecture`) checks the assemblies each compiled project actually uses, method bodies included, and fails when a rule is broken. Known exceptions would be listed in `LayerRulesAllowlist`, each with the story that removes it; the list is empty since GU-82. An entry that no longer occurs also fails the test, so the list only shrinks. A new project under `src` must be given its layer in the test, or the test fails.

## How Consuming Applications Use GroundUp

A typical consuming application:

1. Creates entity classes extending `BaseEntity` (optionally implementing `IAuditable`, `ISoftDeletable`, `ITenantEntity`)
2. Creates DTOs as records
3. Creates Mapperly mappers (entity ↔ DTO)
4. Optionally creates custom repository, service, or controller classes extending the base classes
5. Wires up in `Program.cs` using extension methods:

```csharp
builder.Services.AddGroundUpApi();                              // Services + validation
builder.Services.AddGroundUpApiPostgres(connectionString);      // EF Core + Postgres
builder.Services.AddGroundUpEvents();                           // Event bus
```

The consuming app only writes the parts unique to its domain. GroundUp provides the infrastructure.

Applications that use the auth endpoints and middleware also call `AddGroundUpAuth(...)`, `AddGroundUpAuthApi()` (CSRF protection) and `AddGroundUpAuthKeycloak()`, then `app.UseGroundUpAuth()` (after `app.UseGroundUpSecurityHeaders()` and `app.UseGroundUpMiddleware()`). `UseGroundUpAuth` refuses to start without `AddGroundUpAuthApi()`.

## Settings Cascade

A setting is resolved along a **scope chain ordered most specific first**, for example `User → Group → Case → Tenant → System` in an application that defines those levels. The first level with a value wins; each parent level is the default for the levels below it, and the definition's default value applies when no level has a value. Levels are shared with the rest of GroundUp (`ScopeLevel`, table `ScopeLevels`, GU-105) and registered in code: `AddGroundUpScopes` registers `System` and `Tenant` (unless `WithoutTenantLevel()`), applications add their own with `AddLevel(key, name, parentKey, inheritsRoles)`, and `ScopeLevelSeeder` syncs the registrations to the table at startup (levels cannot be created, changed or deleted over the API). Code finds levels by key (`ScopeLevelKeys.System`, `ScopeLevelKeys.Tenant`), never by name, and definitions list their levels with `AllowedLevelKeys`. System is an ordinary level with one scope, `ScopeIds.System`: System values are stored under that id, so every value row has a scope and (definition, level, scope) is unique. `PUT /api/settings/{key}` still accepts an empty `scopeId` at the System level; any other level needs one (`400` otherwise). Applications that add deeper levels register their own `IScopeChainProvider`, which must keep the most-specific-first order. There is no parent-level lock. Rules that limit a child by its parent (such as the session timeouts below) are written as an `ISettingWriteValidator`.

Settings are cached in memory. A change made through `ISettingsService` clears the cache on the instance that made it; other instances see it after the cache TTL (15 minutes by default) until the caching module (Phase 15, GU-47) provides shared invalidation.

## Sessions (Administrator Notes)

Diagrams: [signing in](docs/auth-flows.md#signing-in), [on an organization's own address](docs/auth-flows.md#signing-in-on-an-organizations-own-address), [a System Admin's sign-in](docs/auth-flows.md#a-system-admins-sign-in), [signing in again after the session limit](docs/auth-flows.md#signing-in-again-after-the-session-limit), [the sign-in callback](docs/auth-flows.md#the-sign-in-callback).

**Two timeouts, as runtime settings** (group "Security > Sessions"):

| Setting | Range | Default | Meaning |
|---|---|---|---|
| `auth.session.token-lifetime-minutes` | 2 to 120 | 15 | How long a sign-in token is valid. Also the inactivity timeout: a user who makes no request for this long must sign in again. |
| `auth.session.absolute-lifetime-minutes` | 10 to 1440 | 480 | The longest a session can last from the user's last real sign-in, however active they are. Must be at least the token lifetime. |

- Both can be set at the **System** level and per **tenant**. A tenant value can only **shorten** the System value: a longer one is rejected when it is written, and if the System value is later lowered below an existing tenant value, the System value applies.
- A change applies from the next token issue or refresh. Existing tokens keep their expiry, but the absolute limit is checked against the current value at every refresh and tenant switch, so shortening it takes effect without waiting.
- The session is counted from the identity provider's `auth_time` (when the user really authenticated), so a silent single sign-on does not restart it. Every login request carries `max_age` with the absolute lifetime, so Keycloak asks for credentials when its own session is older. When a session has reached the limit the API returns `401` with `errorCode: REAUTH_REQUIRED`; the client then starts `POST /auth/login?forceLogin=true`.
- No token expires later than the user's last sign-in plus the absolute lifetime.
- `GET /auth/me` returns `issuedAt`, `expiresAt` and `authTime` (UTC) from the current token, so a browser client can show the session's times without reading the HttpOnly cookie.
- Only a System Admin can change the System values. A Tenant Admin (or a user with `settings.update` there) can change their tenant's values, from that tenant. See **Settings authorization** below.

**Settings authorization (GU-77, GU-91).** Enforced in the settings services, so it applies to the API and to SDK callers alike. For a value at scope S (`SettingsAuthorizer`, in the auth module):

1. A write or delete needs S to be the request's scope (GU-112) or below it: scopes above are read-only for everyone, System Admins included; to change one, open it (its own tab).
2. A System Admin is allowed.
3. At S: `settings.read` to read, `settings.update` to set a value and `settings.delete` to clear one (an empty value clears, so it needs the delete key): one key per operation, none implied (GU-118), counting the roles S inherits (a child tenant). A **Deny** there refuses, whatever is held above.
4. Above S, nearest first: the same three with `settings.below.read`, `settings.below.update` and `settings.below.delete`; allowed at an ancestor allows; denied there refuses. A "below" key does not count at the scope it is held at. The built-in Admins hold every key, so an organization's Tenant Admin manages its projects' settings. Seeing every child scope in the settings tree takes `settings.below.read` or `auth.scopes.delegate`.

| Operation | Rule | Mechanism |
|---|---|---|
| Write or delete a value | The rule above; while setup is incomplete, the wizard's keys at System need no user | `ISettingsAuthorizer.AuthorizeWriteAsync` / `AuthorizeDeleteAsync`, called inside `SettingsService` |
| List settings, read one effective value over HTTP (`GET /api/settings`, `GET /api/settings/{key}`) | The read rule at the request's scope; secrets masked | `ISettingsAuthorizer.CanReadAsync`, inside `SettingsService`; refused with `403 PERMISSION_REQUIRED` naming `settings.read` |
| Create, update, delete groups, definitions | System Admin | `[RequiresSystemAdmin]` on `ISettingsAdminService` |
| List groups and definitions | `settings.read` | `[RequiresPermission]` on `ISettingsAdminService` |
| Read one effective value in code (`GetAsync<T>`), list levels, ensure a definition | open (login, seeders and the app read these with no user); `GetAsync<T>` returns the real value, secrets included | none |

- **Why in the service.** The rules depend on the scope and on rights held above it, which an attribute checked at the request's scope cannot express. `IPermissionService.GetDecisionAtScopeAsync` tells a Deny apart from nothing granted, so a Deny at S beats a "below" right above.
- **Registration.** Applications register the admin service with `AddAuthorized<ISettingsAdminService, SettingsAdminService>()`; with the auth module registered, the app refuses to start without it. `ISettingsService` needs no proxy. Without the auth module, settings are not restricted (`AllowAllSettingsAuthorizer`).
- **Cost.** A cached permission decision per chain scope and key; chains are a handful of scopes.
- **First-run setup.** While setup is incomplete, the wizard's keys (`SettingsSetupAllowlist`) can be written at the System level with no user. After setup completes this no longer applies.
- **Writes (GU-91).** An empty value clears the value at that scope, so it inherits again (a required setting keeps its System value). A value must parse as the definition's data type (invariant culture; Bool `true`/`false`; Date `yyyy-MM-dd`; DateTime ISO 8601; Json parses; decimals without thousands separators), be one of its options when it has some, and be a JSON array of such values when it allows several. A scope its level does not know is refused. Secrets are masked in `SettingChangedEvent` too. A row without a value (written before empty writes cleared) counts as no value.
- **Reading over the tree (GU-91).** `GET /api/settings/{key}/values` (`ISettingsTreeService.GetChainAsync`) gives the key along the request's chain, System first: each scope's own value (hidden where the caller may not read there, masked when secret), the effective value and its source, and `canEdit` (may set) and `canDelete` (may clear), both only for the request's scope. `GET /api/settings/{key}/values/children?parentLevel=&parentScopeId=&level=` gives a page of a scope's children at one level, at or below the request's scope: every child for someone with `settings.below.read` (or `auth.scopes.delegate`) at the parent or above, else the ones they are a member of (`ISettingsScopeBrowser`); `overridesOnly=true` keeps the children with their own value. Cost: a chain is the definition, the chain (cached) and one values query; a page of children adds the hierarchy's page and one values query, whatever the page. `GET /api/settings` and the definitions and groups lists are paged (`FilterParams`).
- **Deleted scopes.** An application that deletes a scope of its own level calls `ISettingsService.DeleteValuesForScopeAsync` next to the auth module's `OnScopeDeletedAsync` (the sample's `ProjectService` does), so the scope leaves no values behind.
- **Migrations.** GU-91 removed `SettingDefinition.CustomValidatorType` (use `ISettingWriteValidator`); an application that owns the settings tables adds a migration dropping the column (the sample's `RemoveSettingCustomValidatorType`).
- **Secrets** are masked in every API read for every user. There is no way to read a secret value through the API. Only in-process code reads the real value, through `GetAsync<T>`, which no endpoint exposes.
- **Errors.** No user: 401 for writes. Not allowed: 403. A caller without read rights also gets 403 for an unknown key, so the API does not reveal which keys exist.
- Object-level security (for example, groups that see only some documents) is a separate, future design in the Security module. `ISettingsAuthorizer` is the extension point it can plug into.
**Revoking access when a membership ends (GU-71).** This is the one place that states the guarantee.

- When a user leaves a tenant, every GroundUp token they hold for that tenant and issued before the leave is rejected: the request is treated as unauthenticated (401 on protected endpoints) and the token cannot be refreshed. Tokens for the user's other tenants keep working. A token issued after the user rejoins works.
- The user's cached permissions for that tenant are evicted at the same time.
- **Guarantee:** immediate on the application instance that handled the leave. Other instances accept such a token until it expires, at most the token lifetime (default 15 minutes, maximum 120), until the caching module (Phase 15, GU-47) replaces the in-memory `ITokenRevocationStore` with a shared one. A restart forgets revocations; the same token-lifetime bound applies.
- **Production guard:** in the Production environment the app refuses to start with the in-memory store unless `GroundUp:Auth:AllowInMemoryTokenRevocationStore` is `true`. Set it only for a single-instance deployment.
- Every path that ends access calls `ScopeAccessRevoker` (`GroundUp.Auth.Services.Membership`; was `TenantAccessRevoker`) after the change is saved: leaving a tenant (`IMembershipService`), an admin removing a member or a role (`IMemberManagementService`, `IUserRoleService`), the membership cascade, deleting a scope, revoking an invitation, and merging a pending user record into the signed-in user. A new path that ends access must call it too. User deactivation is not built yet. Token cutoffs are per tenant (`tid`): ending a membership below a tenant evicts the user's cached permissions, and their next check reads the database.

**Keycloak's own limits are the outer boundary.** The realm's **SSO Session Idle** and **SSO Session Max** (Realm settings → Sessions) apply to every user of the shared realm and cannot be set per tenant. They are the system administrator's responsibility in the Keycloak admin console, and they are the values a compliance reviewer will look at alongside the two settings above. `keycloak/realm.json` sets 30 minutes idle and 8 hours maximum for development, equal to the default absolute lifetime; the organization's own session policy decides the final numbers. If `auth.session.absolute-lifetime-minutes` is raised above the realm's SSO Session Max, Keycloak's limit becomes the real one. GroundUp does not read the realm values at startup to warn about this (that would need an admin API call at every start); keep the two in step by policy.

**Cookies.** Every auth cookie is HttpOnly and takes `Secure` from `GroundUp:Auth:CookieSecure`; the application refuses to start with `CookieSecure=false` outside Development.

| Cookie | Purpose | SameSite | Domain | Expires |
|---|---|---|---|---|
| `AuthToken` | GroundUp session token | `CookieSameSite` (default Strict) | `.{auth.application.default-domain}` | with the token |
| `IdToken` | `id_token_hint` for logout | as `AuthToken` | as `AuthToken` | with the auth cookie |
| `AuthState` | login flow state across the redirect to Keycloak | Lax (Strict would drop it on the return from Keycloak) | host only | 30 minutes (`FlowStateExpirationMinutes`) |
| `CsrfToken` | antiforgery cookie token | Strict | host only | browser session |

With a default domain such as `example.com`, the cookie is shared by `example.com` and every `{slug}.example.com`; on an organization's host, the host check answers a session for another organization with `409 TENANT_SWITCH_REQUIRED` (`401 REAUTH_REQUIRED` for an enterprise organization). A single-label default domain such as `localhost` logs a warning and the cookies stay host-only, because browsers refuse `Domain=.localhost` on `acme.localhost`. Each host then keeps its own sign-in; Keycloak's session makes the second sign-in silent. This is the dev setup (`dev-setup.ps1` sets `localhost`).

**CSRF.** A POST, PUT, PATCH or DELETE authenticated by the `AuthToken` cookie must send the token from `GET /auth/csrf` in the `X-CSRF-Token` header, or it gets `403 CSRF_VALIDATION_FAILED`. A browser client calls `/auth/csrf` once after sign-in, keeps the token in memory, and calls it again after a 403. Requests with an `Authorization: Bearer` header (mobile apps, services, MCP clients) need no CSRF token.

**Returning to the app after sign-in (GU-87).** `POST /auth/login`, `/auth/signup`, `/auth/invitations/accept` and `/auth/join-links/join` take an optional `returnUrl` query parameter. It is stored on the flow state and never read from the callback's query string.
- **Rules** (`ReturnUrlRules`, in the services so SDK callers get the same check): a path on this site only. It must start with a single `/` (not `//` or `/\`), contain no `\`, `#` or control character, be at most 2048 characters, and not be the callback path or under it. Anything else is refused with `400 INVALID_RETURN_URL` before any flow state or cookie is created. There is no allowlist for other domains.
- **Outcome.** The callback answers `302` with a relative `Location` (the browser stays on the host it called) and adds one of these to the return URL's query string, replacing any earlier values:

| Outcome | Added |
|---|---|
| Signed in with a current tenant | `result=signed_in` (and `alreadyMember=true` after an invitation or join link used by an existing member) |
| Signed in, organizations to choose from | `result=tenant_picker` |
| Signed in, no organization yet | `result=no_tenant` |
| Any error once the flow state is found (including a state cookie mismatch, a used, expired or failed flow, and the flow handlers' codes) | `error=CODE` |
| The identity provider reported an error (`?error=access_denied`) | `error=IDP_ERROR&idpError=access_denied` |

- The redirect never carries the token or the error message; the cookie is set before it. A state cookie mismatch is still refused; the state is only read to find the return URL.
- **Without a return URL** (and when the state is unknown) the callback answers JSON as before. The one change for JSON clients: an identity-provider error now gives `400 IDP_ERROR` instead of "Missing code or state", and the flow state is marked failed.
- **Identity-provider errors** mark the flow failed only when the request carries the matching state cookie and the flow is still pending, so a state token alone cannot end someone else's sign-in. The provider's `error` is passed on only if it matches `^[a-z_]{1,64}$`; `error_description` is logged (up to 200 characters) and never returned.
- Logout is unchanged: it returns to `/`, because Keycloak needs each post-logout address registered.

## Email Verification (GU-74, GU-75)

Diagram: [sign-up that creates an organization](docs/auth-flows.md#sign-up-that-creates-an-organization).

**Keycloak decides who may sign in with an unverified email.** A realm with **Verify email** on (Realm settings › Login) holds a new registration, or a sign-in by an unverified account, until the person clicks the link Keycloak emails them; the app's callback is not reached before then. Enterprise realms are created with it on. Project Tracker's dev realm has it off (`KC_VERIFY_EMAIL`, default `false` in `docker-compose.keycloak.yml`) so tests and quick runs need no mailbox; `.env` turns it on.

**GroundUp reads `email_verified` in four places, and only there**, each because an email is what links the person to something they did not create:

| Where | Why | Without a verified email |
|---|---|---|
| `SignInUserResolver` | a sign-in claims a pending user record (made by an invitation) by email | the pending user is not claimed; a new user is created |
| `InvitationFlowHandler`, with `auth.invitations.require-verified-email` on | accepting an invitation by email | `EMAIL_NOT_VERIFIED` |
| `EnterpriseSignIn` (through `SignInUserResolver`) | on an enterprise host, the pending user claimed by email carries the invitation | the invitation is not found: Pre-registered only refuses (`INVITATION_REQUIRED`); Open joins with the default role |
| `EnterpriseOrganizationService.HasVerifiedSharedRealmEmailAsync`, with `auth.enterprise.creation` = `verified-users` | each organization costs a realm, so only a reachable person creates one | `EMAIL_NOT_VERIFIED` |

Nothing else refuses an unverified email: there is no GroundUp setting that repeats the realm's Verify email. A new feature that trusts an email to link a person to existing data reads `email_verified` too, and is added to this table.

**The sign-up window.** A sign-in's flow state (with the organization name typed at sign-up) and its `AuthState` cookie last `GroundUp:Auth:FlowStateExpirationMinutes`, default 30: Keycloak's default **Login timeout**, the time it keeps an unfinished registration open while the person verifies (the email's link expires sooner, and Keycloak offers to resend it). A longer value would not help, since Keycloak gives up first; keep it in step if the realm's Login timeout changes. After it, the callback answers `FLOW_EXPIRED`.

**Another browser.** A verification link opened in another browser or device verifies the email, but Keycloak has no registration there to finish, so the callback is never reached and nothing is created. The person signs in and creates the organization again. Keeping a pending sign-up until verification was rejected: the app does not know which account is signing up until the callback.

## Scoped Access (GU-105)

Access is granted at **scopes**. A scope is one node of a **level**: System (one scope, `ScopeIds.System`), Tenant (each organization, nesting through `ParentTenantId`), and any level an application adds, such as the sample's Project under Tenant. Memberships, roles, policies and role assignments all store a `(LevelId, ScopeId)` pair, so a new level needs no new tables.

**Levels and hierarchies.** Levels are registered in code (`AddGroundUpScopes(l => l.AddLevel(key, name, parentKey, inheritsRoles, allowsNesting))`) and synced to `ScopeLevels` at startup; every level below System is optional (`WithoutTenantLevel()`), and three setups are tested: no Tenant level, tenants only, several levels. Each level has an `IScopeHierarchy` that answers "what is this scope's parent, name and children" (and finds scopes by name, for the scope picker's search) from the app's own table (`TenantScopeHierarchy` reads tenants; the sample's `ProjectScopeHierarchy` reads its projects). `IScopeChainService` walks a scope up to System (the **chain**) and caches it for 15 minutes under `scope-chain:{levelId}:{scopeId}`.

**Access versus isolation.** Two different questions, kept apart:
- *Isolation* is which rows a tenant's code can see. `BaseTenantRepository` still filters the app's own data by the current tenant; nothing in GU-105 changes that.
- *Access* is what a user may do at a scope: memberships and roles at scopes, checked by the permission service. Roles and policies are owned at a scope and visible at that scope and below.

**Current scope.** Each request may name its scope in the `X-GroundUp-Scope: {levelKey}:{scopeId}` header (GU-112), so two browser tabs can work in two scopes, in one organization or two, with one sign-in. `RequestScopeResolutionMiddleware` is the one place that turns a request into its scope and tenant: it checks the scope with the entry rule below (cached two minutes, keyed by the user's and the chain's permission versions, so a removal applies on the next request) and runs the request in that scope and its organization. A malformed header is `400 INVALID_SCOPE`; a scope that does not exist or that the user may not enter is `404 SCOPE_NOT_FOUND` either way. A scope in another organization than the token's also needs the token to be good there: an enterprise organization (its own realm) is `401 REAUTH_REQUIRED`, as is a session past that organization's maximum lifetime (`auth_time`); a revocation there is `401`. On an organization's subdomain, a scope of another organization is `403`. The header is ignored on `/auth/*` (except `GET /auth/me`) and `/setup/*`. Without the header the token's defaults apply: its `scp` claim when present, else its tenant (`tid`), else System (`JwtCurrentScope`; `FixedCurrentScope` for background jobs and SDK use). `POST /auth/set-scope` and `/auth/set-tenant` change those defaults. Nothing else reads `tid` or `scp`: `ClaimReadRulesTests` fails on a read outside its allowlist. Pages carry the scope in their URL, so apps call `app.UseGroundUpSecurityHeaders()` (`Referrer-Policy: same-origin`) to keep it from other sites. Entering a scope is allowed for a System Admin, an Active member there, a holder of a role counted there (a parent tenant's role in a child tenant), or someone holding `auth.scopes.delegate` above it. `/auth/me` returns the scope and its chain; a tenantless session shows System only to System Admins and System members. The picker (`/auth/me/scopes`) and `GET /api/scopes/{levelKey}/{scopeId}/children` list every child to someone who may manage below the parent, else the children they are a member of and, when they qualify at the parent, the children with an implicit role (paged in the database).

**The check.** `HasPermissionAtScopeAsync(user, key, scope)`; `[RequiresPermission]` checks the current scope.
1. A System Admin (the built-in role at System, held through an Active System membership) passes everything.
2. Otherwise the user's grants are read at the **counted scopes**: the scope, then each ancestor for as long as the level below it inherits roles (`InheritsRoles`). Tenant inherits, so a parent tenant's roles count in a child tenant; Project Tracker's Project does not, so a tenant role does not count inside a project until it is granted there, or given to the tenant's members as the project's implicit role. The same query also reads the implicit roles of those scopes that the user holds (see **Implicit roles** below).
3. `PermissionEvaluator` applies the GU-103 rules with "tenant" read as "scope": a built-in Admin role makes every key allowed at its scope, a Deny wins, and a Deny at a scope does not restrict that scope's own Admins.

**Built-in Admin roles.** One per level, owned at System and named `{Level} Admin` ("System Admin", "Tenant Admin", "Project Admin"), seeded by `LevelAdminSeeder`. Code identifies them by `IsBuiltIn` and the assignable level, never by name. They cannot be renamed, deleted, made default or given policies (`ROLE_IS_BUILT_IN`).

**Roles an application defines in code (GU-113).** An application contributes roles the way it contributes permissions: an `IBuiltInRoleProvider` returns `BuiltInRoleDefinition(Name, Description, AssignableLevelKey, PermissionKeys)` records, registered with `AddBuiltInRoles<T>()` (GroundUp.Auth.Services). `BuiltInRoleSeeder` (order 30, after the permission and level Admin seeders) creates each role and a policy of the same name, both owned at System, so every organization and scope below sees them as defined above, read-only. At every start the policy's permissions are made equal to the definition's (added, removed, set to Allow) and the role's description follows it. Nothing is deleted, and a held role keeps its assignable level (a mismatch is logged). They are ordinary roles, not `IsBuiltIn`: they can be assigned and used as an implicit role. An unknown permission or level, a System-only permission in a role below System, a duplicate name, or a role with no permission stops the start with every problem listed. `BuiltInRoleScanner.Scan` lets an application's unit tests check its providers. The framework knows nothing of what a role means: Project Tracker's Project Viewer and Project Member are its own data. Because they are owned at System they show in every organization's Roles and Policies lists.

**Roles and policies at a scope.** A role or policy is owned at a scope and listed at that scope and below, with `ownerLevelKey`, `ownerScopeId`, `ownerName` and `isInherited`. Inherited ones are read-only (403 naming the owner): they are changed at their owner scope. A role is assigned at one level (`assignableLevelKey`): the owner's level by default, or a level below it (a tenant's role for its projects). Policies owned above can be attached to a role. System-only keys (`PermissionKeysAuth.SystemOnly`) belong only in policies owned at System, attached to roles assigned at System.

**Granting** (`RoleGrantPolicy`, at a scope S):
1. The role must be visible at S (owned on its chain) and assignable at S's level (404, or 400 `ROLE_NOT_ASSIGNABLE_HERE`), and the person an Active member at S (409 `NOT_A_MEMBER`; invitations and join links grant to the Pending membership they create).
2. The System Admin role: a System Admin only. A level's Admin role: a System Admin, or an Admin anywhere in S's chain. Any other role: also a holder of `auth.roles.assign` at S, or at an ancestor together with `auth.scopes.delegate` (`ScopeRightFinder`); Admins hold every key, so an Admin above can always manage below.
3. A holder of `auth.roles.assign` must hold the role's permissions where the right was found (the GU-96 escalation guard), and can lift its Denies there.
4. Then the application's `IRoleAssignmentRule`s.

The last active System Admin, and the last active Tenant Admin of a top-level tenant, cannot be removed or leave (`LAST_SUPERADMIN`, `LAST_ADMIN`). Deeper scopes have no guard: an Admin above can always repair them.

**Membership.** Each level has a membership rule, set when the app registers it (`AddLevel(..., membershipRule:)`, stored on the level row): `AnyAncestor` (the default) needs an Active membership at some scope above, up to System; `Parent` needs one at the scope directly above; `None` needs nothing, and people join by invitation (GU-109; until then a direct add is refused with `INVITATION_REQUIRED`). A membership below the top level hangs under the membership that let it in (`ParentMembershipId`: the parent scope's, or under `AnyAncestor` the nearest one above). `POST /api/members` adds an existing user who meets the rule; nobody is added directly to a top-level tenant (organizations are joined by creation, invitation or join link) or to System (`/api/system/members`, System Admins, by email of a user who has signed in). Removing a member or leaving ends that membership, with its roles, in one transaction with row locks (`MembershipCascade`). Each membership below it then follows its own level's rule: under `Parent` it ends too; under `AnyAncestor` it moves under the person's nearest other Active membership above and stays, ending only when none is left; under `None` it is detached and stays. Adding the person again reactivates only the one membership, under the membership found now. A role grant locks the membership row while it checks it, so a cascade cannot slip in between. `ScopeAccessRevoker` (was `TenantAccessRevoker`) then evicts caches and records the token revocation cutoff for a tenant.

**Scope lifecycle.** An application that creates scopes of its own levels calls `IScopeLifecycleService`: `CanCreateUnderAsync` before saving (an Active member of the parent, or a System Admin), `OnScopeCreatedAsync` after (the creator's membership and the level's Admin role), and `OnScopeDeletedAsync` before deleting (memberships at the scope and below, their assignments, and the roles and policies the scope owns; 409 while one of those is used elsewhere). The app's rows and the auth rows may live in different databases, so the app undoes its save when the access step fails (the sample's `ProjectService`). Organization provisioning uses the same steps for a new tenant.

**Cost.** A check at a tenant is 3 queries cold (System Admin, chain, grants) and 1 warm (System Admin), whatever the tenant depth; at a project under a tenant 4 deep, 4 cold and 1 warm. Cached permission entries carry the version of every scope of the full chain (`PermissionCacheVersions`, keyed by scope), so a change at a role's or policy's owner scope reloads every affected entry; assignments and memberships bump the user's version.

**Implicit roles (GU-116).** A scope whose parent is below System (a project, a child organization) may have one **implicit role**: every member of the parent scope holds role R there, without a membership row per person. It is what an application maps its access levels onto (Project Tracker's projects in GU-113: Private = none, Limited = a viewer role, Open = a member role). Stored in `AuthScopeImplicitRoles` (the scope, its parent, the role), set through `IScopeAccessService` and `GET`/`PUT /api/scopes/{levelKey}/{scopeId}/implicit-role`.
- *Who holds it:* anyone with an Active membership at the parent, or an explicit role counted at the parent. Implicit roles never qualify anyone, so they do not chain. System Admins need nothing.
- *Who may set it:* as for granting R to everyone at the scope (`RoleGrantPolicy` with no recipient): `auth.roles.assign` at the scope, or above with `auth.scopes.delegate`, holding R's permissions; replacing or clearing a role also needs the right to remove it. R must be visible at the scope and assignable at its level, and not a built-in Admin role (`ROLE_IS_BUILT_IN`). System and top-level organizations refuse with `SCOPE_HAS_NO_PARENT`: organizations stay isolated.
- *The check:* the implicit grants join the explicit ones in the same `UNION ALL` query (`ImplicitGrantCandidates`: each counted scope with a parent below System, with the parent's counted scopes), so a check costs what it did. They count like any grant: a Deny wins, and the Admin rules are unchanged. Each grant row carries `ImplicitFromScopeId`, and the permission explanation names the source ("as a member of Acme").
- *Entering and listing:* a holder may enter the scope (they have a grant there). The children list and the search include the scopes a person can open this way (`OpenableChildren`; `IScopeHierarchy.GetChildrenAsync(..., onlyScopeIds)` pages over the ids in the hierarchy's own store: a fixed number of queries for 10,000 children). The tree shows them when their parent is expanded.
- *Members and grants:* the members list shows explicit memberships only. Granting a role to someone who holds the implicit role but is not a member gives them a membership (or reactivates their ended one) in the grant's transaction. Removing a member ends their explicit membership and roles; while they qualify at the parent they keep the implicit role (`keepsImplicitRole` in the response), as a Jira Limited or Open project cannot shut out one member of the site.
- *Changes:* setting or clearing bumps the scope's cache version, and losing the parent membership bumps the user's, so changes apply on the next request (per process, like every permission change until the caching module, GU-47). A role used as an implicit role cannot be deleted (`ROLE_IN_USE`); deleting a scope removes its implicit role and its children's. Scopes do not move; an operation that reparents one must update the stored parent.

**People of a scope (GU-92).** `IScopePeopleService` (and `GET /api/scopes/{levelKey}/{scopeId}/people`) lists a scope's Active explicit members as id and display name, sorted and searched by name, paged, and filtered by ids (`multiValueFilters[userId]`, for the names a filter chip shows, GU-92B), for anyone who may enter the scope: what an application needs for an "assign to" picker without giving everyone `auth.members.read`. It never returns email addresses (a person without a display name shows the part of the email before `@`) and is not searchable by email, which would reveal it. People who only hold the scope's implicit role are not listed, as on the Members page. `FindAsync(scope, userId)` tells an application whether one person is such a member, for validation.

**Addresses (GU-117).** Scopes are addressed by keys, not ids, so a link names its organization and project the way Jira's do (`app.example.com/acme/projects/WEB/issues`, or `acme.example.com/projects/WEB/issues` on the organization's own host).
- *Keys on scope records:* `ScopeNodeInfo`, `ScopeNode` and the scope DTOs (`ScopeItemDto`, `ScopeTreeNodeDto`, `SessionScopeDto`, `SettingNodeDto`) carry an optional `Key`: an organization's slug, an application level's key (Project Tracker's project key); none for System. `IScopeHierarchy.FindByKeyAsync(parent, key)` finds a child by key in one read and returns null by default, so a level without keys needs nothing. Keys compare without regard to case; links use the stored form. A hierarchy may also answer for a key the scope had before (Project Tracker keeps a project's old keys, GU-113): the node carries the key it has now, so the client replaces the address with it.
- *Resolving an address:* `GET /api/scopes/resolve?tenant={slug}&level={levelKey}&key={key}` (or `level=system`) answers the scope and its chain. A scope that does not exist and one the caller may not enter are the same 404, so an address does not reveal a private scope. Left out, `tenant` is the request host's organization. The `X-GroundUp-Scope` header and the host check skip this path: resolving a new address must not depend on the scope the tab was in. A fixed number of queries at any depth.
- *Slugs:* unique everywhere, and never a reserved word: `AuthReservedSlugs.BuiltIn` (`api`, `auth`, `admin`, `system`, …) and the application's `AuthOptions.ReservedSlugs` (its top-level page words). Creating an organization skips a reserved slug as a taken one; a startup check warns about existing ones. Slugs do not change.
- *Hosts:* any active organization is served on `{slug}.{auth.application.default-domain}`. On that host the host check serves the organization and the scopes under it, child organizations included (`acme.example.com/acme-west/…`), and refuses other organizations' scopes. Requests in the System scope pass, so System Admins can administer the system from any host; `POST /auth/login?system=true` signs a System Admin in through the shared realm whatever the host (`FlowType.SystemLogin`), ending in a session with no organization, and refuses anyone else (`SYSTEM_ADMIN_REQUIRED`). Whether a sign-in carries over to an organization's host depends on the cookie domain (see **Cookies**): shared with a two-label default domain, host-only with `localhost`.
- *In a web client (Project Tracker's, `src/routing/`):* the routes are `/$org/…`, `/$org/projects/$key/…` and `/system/…`; a page's address is its scope, so each tab works in the scope it shows. On an organization's own host the router's rewrite adds a placeholder segment (`-`) for `$org` to the address it reads and removes it from the links it writes, so one set of routes serves both hosts. Each address is resolved once and kept under the session's cache key (an organization's slug never changes; a project's key can, the old key still resolving to the project, so a change is shown after the session's cache is refreshed); lost access still shows, because loading the session in the scope and every API call there are refused. Administration pages exist under all three prefixes (`adminPaths.ts`), and the application's top-level page words go into `AuthOptions.ReservedSlugs` (`pageWords.json`), so no organization's slug can hide a page.

**Renames.** `UserTenant` became `Membership` (`AuthMemberships`), SuperAdmin became System Admin (`AuthRoleNames.SystemAdmin`; the `LAST_SUPERADMIN` code is kept), TenantAdmin became Tenant Admin (`AuthRoleNames.AdminOf(levelName)`), `[RequiresRole]` became `[RequiresSystemAdmin]`, `settings.manage.tenant` became `settings.manage` (GU-105; GU-118 then split it into `settings.update` and `settings.delete`), `HasPermissionForTenantAsync` became `HasPermissionAtScopeAsync`, and the System tenant row is gone (System is a scope).

## Members, Invitations and Join Links (GU-68)

Diagrams: [accepting an invitation](docs/auth-flows.md#accepting-an-invitation), [joining through a join link](docs/auth-flows.md#joining-through-a-join-link), [simple sign-up into the default tenant](docs/auth-flows.md#simple-sign-up-into-the-default-tenant).

**Membership status.** `Membership.Status` is `Active`, `Inactive` or `Pending`. A pending membership is created when someone is invited; it becomes `Active` when they accept. Only roles held through an `Active` membership at the role assignment's own scope count for permissions (GU-105: memberships exist at every level, see **Scoped Access**). Each role grant records its `Source` (`Manual`, `Invitation`, `JoinLink`, `DefaultRole`, `Provisioning`), so the same role can be held for more than one reason and removing one grant leaves the others.

**Role assignment rules.** Every role grant and removal goes through `IUserRoleService` (or its internal writer, which the flows use after the same checks):

| Role | Who can grant or remove it (at a scope S) |
|---|---|
| System Admin | a System Admin |
| A level's Admin (Tenant Admin, Project Admin) | an Admin at S or above it, or a System Admin |
| Any other role | as above; or a holder of `auth.roles.assign` at S (or above it with `auth.scopes.delegate`) who also holds every permission the role grants (GU-96, `PERMISSION_NOT_HELD`) |

Applications can add rules with `IRoleAssignmentRule`. The last Tenant Admin of a top-level tenant cannot be removed (`LAST_ADMIN`), and nor can the last System Admin (`LAST_SUPERADMIN`). Removing a member needs the right to remove each role they hold. The full rules are in **Scoped Access**.

**Admin endpoints** (under `/api`, so the host and token tenant must match):

| Endpoint | Permission |
|---|---|
| `GET /api/members`, `DELETE /api/members/{userId}` (with the cascade) | `auth.members.read` to list, `auth.members.delete` to remove (at the current scope, or above it with `auth.scopes.delegate`) |
| `POST /api/members` (`{ userId }`, GU-105: someone who meets the level's membership rule; refused at System, directly under it, and at a level with rule `None`) | `auth.members.create`, as above |
| `GET /api/members/candidates` (people who meet the rule and are not members yet, with the nearest scope above where they are), `POST /api/members/bulk` (`{ userIds, roleId? }`, up to 100; those who can be added are, each person reported with what happened) | `auth.members.create`, as above; the role is checked once for the caller before anyone is added |
| `POST`/`DELETE /api/members/{userId}/roles/{roleId}` (optional `?level=&scope=`, at or below the current scope) | the role rules above |
| `GET`/`POST /api/system/members` (`{ email }`), `DELETE /api/system/members/{userId}` | System Admin |
| `GET /api/scopes/levels`, `GET /api/scopes/{levelKey}/{scopeId}/children?level=`, `GET /api/scopes/tree` (the caller's scopes and the scopes above them, with `canEnter`), `GET /api/scopes/tree/search?q=` (matches the caller may enter, at most 20, with the scopes above them) | signed in; limited to the caller's reach (the entry rule of set-scope, `ScopeEntryRule`) |
| `POST`/`GET /api/invitations`, `POST /api/invitations/{id}/resend`, `.../revoke` | `auth.invitations.read` (list), `.create` (send), `.update` (resend) and `.revoke`, plus the right to grant the invitation's role (send and resend) |
| `POST`/`GET /api/join-links`, `POST /api/join-links/{id}/regenerate`, `.../revoke` | `auth.joinlinks.read` (list), `.create`, `.update` (regenerate) and `.revoke`, plus the right to grant the link's role (create and regenerate) |

**Public endpoints** (no sign-in needed): `POST /auth/invitations/lookup` and `/auth/invitations/accept`, `POST /auth/join-links/lookup` and `/auth/join-links/join`. Each takes `{ token, forceLogin }`. Lookup returns whether the token is usable, the organization and role names, or a reason (`not_found`, `revoked`, `expired`, `accepted`, `used_up`). Accept and join return the identity provider URL; the sign-in comes back through `/auth/callback`.

**Tokens.** Invitation and join link tokens are random and stored only as a hash. An invitation token is only ever sent by email; the API never returns it. A join link token is returned once, on create and on regenerate. Resend and regenerate replace the token, so the old link stops working.

**Invitations.**
- Settings: `auth.invitations.lifetime-hours` (1 to 720, default 168; System and tenant levels), `auth.invitations.accept-url` (the client's accept page with `{token}` and optional `{tenantSlug}`; invitations cannot be sent while it is empty, `INVITATION_URL_NOT_CONFIGURED`) and `auth.invitations.require-verified-email` (default false).
- The invitation is accepted only by a user whose identity provider email matches the invited email (`INVITATION_EMAIL_MISMATCH`). By default the invitation link counts as proof of the email; with `require-verified-email` the provider must also have verified it (`EMAIL_NOT_VERIFIED`).
- If the invited email has no account in the identity provider, accept opens the registration page with the email filled in. If someone else is signed in, `forceLogin` makes the provider ask for credentials.
- A revoked, expired or used invitation returns `410` (`INVITATION_NO_LONGER_VALID` or `INVITATION_ALREADY_USED`). Revoking an invitation removes the membership still waiting on it. An expired invitation keeps its pending membership until it is resent or revoked.
- When the invitee signs in with an account whose record differs from the pending one, the pending record is merged into it (`User.MergedIntoUserId`) and kept for auditing.

**Join links.** Anyone with the link can join the tenant with the link's role. A link can have an expiry and a maximum number of uses; the last use is counted atomically, so concurrent joins never exceed the maximum. A revoked, expired or used-up link returns `410 JOIN_LINK_NO_LONGER_VALID`. People who already joined keep their membership when a link is revoked. An active member who uses a link is signed in and nothing changes (no use is counted, no role is added). A former or pending member becomes active and gets the link's role; a pending member keeps the invitation's roles too.

**Both flows:**
- A link opened on another tenant's host returns `403 INVITATION_WRONG_ORGANIZATION`.
- Invitations work for enterprise tenants too, with the invitee in the tenant's realm and the link on its host; join links are refused for them (`422 ENTERPRISE_NOT_SUPPORTED`). See **Enterprise Organizations**.
- `POST /api/invitations/bulk` (`{ emails, roleId, expiresAt? }`, at most 50, duplicates once) invites several people with one role and returns one result per email: `created`, `alreadyMember`, `alreadyInvited`, `invalid` or `refused`. A refusal that applies to every email (the role, the link setting) before any is created is returned as the whole result.
- If the person who created the invitation or link has since lost the right to grant its role, acceptance fails with `403`.
- Invitation emails go through `IInvitationEmailSender`. The default `LoggingInvitationEmailSender` sends nothing: in Development it logs the accept link (so you can test without email), elsewhere it logs a warning without the link. Register a real sender until the Notifications module provides one (GU-64).
- **Copy link (GU-69 part 3):** every write that sends an invitation returns its accept link once to whoever sent it, so they can pass it on themselves: `POST /api/invitations` and `/resend` return `SentInvitationDto { invitation, acceptUrl }` (as join links return `CreatedJoinLinkDto`); bulk results carry `acceptUrl` per created invitation; creating an enterprise organization returns `firstAdminAcceptUrl`, and the first-admin invite and resend return `SentInvitationDto`. Only the token's hash is stored, so no read can return a link (`InvitationDto` has none), and nothing logs it. The link is the emailed one, returned even when the email could not be handed to the sender.
- `AddGroundUpAuth` registers `IMemberManagementService`, `IInvitationService` and `IJoinLinkService` with `AddAuthorized`. If an application replaces one of them without `AddAuthorized`, the app refuses to start, because the permission attributes would have no effect.

## Enterprise Organizations (GU-69)

Diagrams: [creating one](docs/auth-flows.md#creating-an-enterprise-organization), [the first admin](docs/auth-flows.md#the-first-admin), [signing in on the organization's address](docs/auth-flows.md#signing-in-on-the-organizations-address), [inviting someone](docs/auth-flows.md#inviting-someone-into-an-enterprise-organization), [one person, two accounts](docs/auth-flows.md#one-person-two-accounts), [someone leaves the company](docs/auth-flows.md#someone-leaves-the-company).

An **enterprise organization** (`TenantType.Enterprise`) has its own identity provider realm, so its users, passwords, sessions, signing keys, identity providers and login rules are its own, and offboarding it deletes the realm. A **standard organization** stays in the shared realm. Part 1 creates the organization, its realm and its app client, and invites its first admin; part 2 signs people in on the organization's host (below). Join links stay refused for enterprise organizations (`422 ENTERPRISE_NOT_SUPPORTED`).

**Why a realm each, not Keycloak Organizations.** Keycloak's Organizations feature keeps every customer in one realm: one set of signing keys, one user store, one admin console. A realm per customer keeps their keys, users and audit events apart, which a FedRAMP-style review asks for.

**Users belong to a realm.** `User.RealmName` is the realm the account lives in (null for the shared realm); `ExternalUserId` (the account's `sub`) stays unique, as Keycloak's user ids are unique across realms. One person with accounts in two realms (a contractor at two customers) is two GroundUp users with the same email; nothing links them, because linking accounts across realms is what the separation is meant to prevent. Email lookups are per realm (`IX_AuthUsers_RealmName_Email_Lower`). A later account-linking story would move identities to their own table.

**Creating one** (`IEnterpriseOrganizationService`, `POST /api/organizations/enterprise` with `{ name, slug, firstAdminEmail }`):
1. Who: a System Admin; or, with `auth.enterprise.creation` = `verified-users`, a shared-realm account whose email the identity provider has verified (`SYSTEM_ADMIN_REQUIRED`, `EMAIL_NOT_VERIFIED`). `GET /api/organizations/enterprise/creation` tells a client whether to offer it, why not (also `ENTERPRISE_NOT_CONFIGURED`, `INVITATION_URL_NOT_CONFIGURED`), and the address pattern.
2. Limits, under a lock: `auth.enterprise.max-organizations` (default 50) for the deployment and `auth.enterprise.max-per-creator` (default 1) per non-System-Admin creator, counting every enterprise organization that is not deleted (`422 ENTERPRISE_LIMIT_REACHED`).
3. The tenant is written as **Provisioning** (`ProvisioningStartedAt` set, inactive) with the realm name `org-{tenantId:N}`. The slug is the organization's host, so a slug in use is refused (`409 SLUG_COLLISION`) instead of replaced.
4. The realm and its app client are created through `IIdentityProviderProvisioner` (Keycloak: `KeycloakIdentityProviderProvisioner`), then the first admin's pending user, membership, Tenant Admin grant and invitation (`Invitation.Kind = FirstAdmin`, one pending or accepted per organization), then the tenant becomes Active. The email is sent last, with a link on the organization's own host.
5. A failure undoes the finished steps newest first (the realm deleted, the rows hard-deleted) and returns the original error (`502 IDP_ERROR` from the provisioner). What an undo cannot remove, `EnterpriseProvisioningSweeper` removes: tenants still Provisioning after `AuthOptions.EnterpriseProvisioningTimeoutMinutes` (10), checked every `EnterpriseSweepIntervalMinutes` (5), idempotent across instances.

The creator does not become a member. A System Admin manages the first admin's invitation: `GET`/`POST /api/organizations/enterprise/{tenantId}/first-admin-invitation` (read; invite again while there is no pending invitation and no admin), `.../resend` (a new token, the old link stops working) and `.../revoke`.

**The realm** is created with: registration open until the first admin joins (closed in part 2), email verification, password reset, brute-force protection, events and admin events kept 90 days, refresh token rotation, `sslRequired: external`, and Keycloak's default RS256 keys. Its settings come from GroundUp settings at System and tenant level (`EnterpriseRealmSettingsResolver`): `auth.enterprise.password-min-length` (default 15, 8 to 128) with `notUsername`, `notEmail` and `passwordHistory(5)`; `auth.session.token-lifetime-minutes` as the SSO idle timeout and access token lifespan; `auth.session.absolute-lifetime-minutes` as the SSO maximum. When one of these changes, `EnterpriseRealmSettingsSync` applies it to the realms it affects; a failure is logged, and a daily check (`EnterpriseRealmCheckIntervalHours`, 24) compares every realm with the settings and corrects it. SMTP is copied from the shared realm except the password, which Keycloak never returns: set `auth.enterprise.smtp-password` (secret) when the SMTP server needs one.

**The organization's address** is `auth.application.public-url` with the slug as the first host label (`https://app.example.com` gives `https://acme.app.example.com`; dev `http://localhost:5173` gives `http://acme.localhost:5173`). The app client's redirect URI is that host's `/auth/callback`. Without `public-url`, creation is refused (`ENTERPRISE_NOT_CONFIGURED`).

**The provisioning credential.** Creating realms needs a master-realm client, which the shared realm's admin client is not. The setup wizard's Keycloak step creates it in the master realm with only the `create-realm` role (its name from `GroundUp:Setup:Keycloak:ProvisioningClientId`, `project-tracker-provisioning` in the sample) and stores its id in the setting `auth.keycloak.provisioning-client-id`; it signs in with its own key (GU-143, below), never a secret. Keycloak gives the creator of a realm admin rights on that realm only, so the client can manage the realms it created and no other. Only `IIdentityProviderProvisioner` uses it (`ProvisioningTokenCache`); everything else keeps the shared realm's admin client. Keycloak quirk: the token that created a realm is refused (403) on it, so the provisioner takes a new token after each create. Without the credential, creation is refused (`ENTERPRISE_NOT_CONFIGURED`). Configuring it again (the wizard step, or the repair after setup) puts the client back to exactly `create-realm`, removing any role added since.

**Lists.** `ScopeItemDto.Tags` carries `enterprise` and `provisioning` for organizations, so a client can mark them; a provisioning organization cannot be entered.

### Signing in on the organization's host (GU-69 part 2)

**One host, one realm.** On an enterprise organization's host every sign-in goes through its realm, and a GroundUp user is one realm account (realm + `sub`, unique index on `RealmName`, `ExternalUserId`). The System sign-in, sign-up, new organization and join links return 404 there; `GET /auth/host` tells a client which host it is on. A shared-realm token never reaches an enterprise organization, and an enterprise account never reaches another organization.

**Cookies per host.** The shared host and standard organizations' subdomains share `AuthOptions.CookieName` across the default domain. An enterprise host uses host-only cookies of its own names (`OrgAuthToken`, `OrgIdToken`; with `CookieSecure` the `__Host-` prefix, so no other subdomain can set them), chosen by `AuthCookieNaming`. Each host reads only its own cookie, so signing in on one never replaces or reads the other's session, though the browser sends the shared cookie to every subdomain. Sign-out ends the session in the organization's realm.

**Who gets in** (`EnterpriseSignIn`, after the realm sign-in), by the person's membership in the organization:
- Active: in. Inactive (removed by an admin): `403 ACCESS_REMOVED`, whatever the join policy.
- Pending with a pending invitation whose email the realm verified: the invitation is accepted with its role.
- Otherwise the organization's join policy (`Tenant.JoinPolicy`, Organization › Sign-in, `GET`/`PUT /api/organizations/sign-in`, permissions `auth.sign-in.read` and `auth.sign-in.update`). **Open** (the default) adds an Active membership with the organization's default role when one is set; someone whose invitation expired joins the same way, without that invitation's role. **Pre-registered only** refuses with `403 INVITATION_REQUIRED` and writes nothing.

**The first admin** accepts on the host and registers in the realm. Then `EnterpriseInvitationAcceptedHandler` closes the realm's registration; the sweeper retries a failure every 5 minutes and the daily realm check keeps it closed. After acceptance a new first-admin invitation is `409`, and the used link `410`. `GET /api/organizations/enterprise/{tenantId}/realm-status` shows a System Admin whether registration is closed and the realm console's address.

**Console rights.** Every TenantAdmin of the organization holds `view-realm`, `view-identity-providers` and `manage-identity-providers` in its realm (`EnterpriseConsoleRights`), so they can connect the company's identity provider and nothing more. The rights follow role changes, and the daily check removes any other console right. Keycloak does not let the provisioning client remove `realm-admin`, so a realm user holding it is logged as a warning instead.

**The company's sign-in.** With an identity provider alias set on Organization › Sign-in, the sign-in sends `kc_idp_hint` (both in the pushed request and in the browser's URL, because Keycloak 26.3 ignores the pushed one), so people go straight to the company's provider. Not for the first admin's registration, nor with `passwordSignIn=true`, the way back to the realm's password sign-in. An unknown alias shows the realm's login page.

**Self-service (GU-69 part 3).** With `auth.enterprise.creation` = `verified-users`, a verified shared-realm account creates the organization from its Session page (Project Tracker seeds that value in every environment, in `ProjectTrackerSettingsSeeder`; GroundUp's default stays `system-admins`, since each organization costs a realm). The creator manages the first admin's invitation (read, resend, revoke, invite again) and sees the realm status until a first admin has joined (`RequireFirstAdminManagerAsync`: System Admins, or `Tenant.CreatedBy` while no first-admin invitation is Accepted); `GET /api/organizations/enterprise/created-by-me` lists their organizations. The first admin's invitation opens the realm's registration with no account look-up, because the shared realm's admin client may not read an enterprise realm.

**Enterprise organizations in the shell.** An organization's `enterprise` tag travels with it everywhere: in lists, and in the scope an address resolves to and the session's chain (`ScopeNode.Tags`, from `TenantScopeHierarchy`), so a client tells it apart wherever it shows it (Project Tracker's gear adds Sign-in).

**For the customer's IT admin:** [docs/enterprise-admin-guide.md](docs/enterprise-admin-guide.md) (connecting their sign-in system, Trust email, who gets in, guests, leavers, the password sign-in). The dev-only `corp-idp` realm plays a company's sign-in system in tests (`apps/ProjectTracker/keycloak/keycloak.md`).

**Invitations.** An invitation into an enterprise organization makes or reuses a pending user of its realm (never a shared-realm or another realm's user with that email) and puts the link on the organization's host, which needs `auth.application.public-url` (`422 INVITATION_URL_NOT_CONFIGURED`). `POST /auth/invitations/lookup` returns `organizationOrigin`, so a page opened on another address moves to the host; `accept` elsewhere is `403 INVITATION_WRONG_ORGANIZATION`. The invitee can also just sign in on the host: the verified email claims the pending invitation, under either join policy.
## Signed Client Authentication (GU-143)

Every Keycloak client the API uses proves who it is with **`private_key_jwt`** (RFC 7523): the API signs a short assertion with its private key, and Keycloak checks it against the API's public keys, which are written into each client (`jwks.string`, so Keycloak never calls the API). **GroundUp keeps no client secret and sends none**: not in settings, not in configuration, not in any call. (Keycloak still generates an unused secret for every confidential client; it refuses a `client_secret` for a Signed Jwt client, which is tested.) Every sign-in also sends its authorization request server to server first (**PAR**, RFC 9126), so the browser carries only a one-time reference that cannot be read or changed.

**When the API talks to Keycloak.** Only at sign-in (PAR, then the code exchange), for admin and provisioning work (their tokens are cached until they expire), and for rotation steps. An ordinary request never calls Keycloak: the API checks its own session token in memory. Signing an assertion is local and takes well under a millisecond.

**The clients.** In the shared realm, the admin client (client credentials) and the app client (code exchange and PAR, PAR required). In every enterprise realm, its app client, created with the keys published at that moment. In the master realm, the provisioning client, which has **its own key** (purpose `Provisioning`): it cannot update its own client, so only a master admin replaces that key (below).

**The keys** are rows of `AuthClientKeys`: `kid` (random), purpose, provider, the provider's reference to the private key, algorithm, public JWK and its RFC 7638 thumbprint, status, origin (Generated or Imported), dates, and the result of the last check of the clients (`LastVerifiedAt`, `TargetsBehind`). Statuses: **New** (published, not signing), **Active** (signing; one per purpose), **Retiring** (still published, no longer signing), **Retired** (removed from every client; the database provider's private key erased; the row kept for the audit trail). Private material never appears in logs, responses, traces or exports; logs name keys by `kid`.

**Providers** (`IClientKeyProvider`): this story ships `database`, which stores the PKCS#8 private key encrypted with AES-GCM under the **master key**. AWS KMS (GU-147), Azure Key Vault (GU-148) and HashiCorp Vault (GU-149) are later packages; the provider is a setting (`auth.client-keys.provider`), and changing it takes effect through a rotation. **Backups** of the database hold only encrypted private keys, useless without the master key, which must never be stored with the database or its backups (G4). If the master key changes, the stored keys cannot be decrypted: repair the clients (below), which replaces an Active key that cannot sign.

**Algorithms.** ES256 (P-256) by default, PS256 (RSA 3072) supported; `auth.client-keys.algorithm` applies at the next rotation. Keycloak's `token.endpoint.auth.signing.alg` is left unset so both work during a switch; Keycloak's `client-jwt` verifies only with the client's public keys, so HMAC and `alg: none` are refused (tested). Both run in .NET's `ECDsa` and `RSA`, which use the operating system's library (FIPS-validated in FIPS mode, GU-144). ML-DSA (FIPS 204) is a new signer once Keycloak verifies it (GU-145).

**Assertions** (`ClientAssertionSigner`): `iss` and `sub` the client id, `aud` the realm's issuer as Keycloak reports it (`KeycloakIssuerCache`, so internal and public addresses both work), a new `jti` each time (Keycloak refuses one used twice, so every retry signs again), `iat` 5 seconds in the past and `exp` 60 seconds later. `ActiveClientKeyCache` reloads the Active key every 60 seconds (`ClientKeyReloadSeconds`). When Keycloak refuses a client (any 401 from the token or PAR endpoint, or a 400 `invalid_client`), the key and issuer are read again and the call is made once more.

**Rotation** (`ClientKeyRotator`, run by `ClientKeyRotationSweeper` every 5 minutes on every instance): (a) a New key with the provider and algorithm settings; (b) published to every client and read back; (c) once every client has it, Active, and the old key Retiring; (d) after the grace period (`ClientKeyRetiringGraceMinutes`, 15: longer than the reload plus an assertion's life plus clock skew), removed from every client and Retired. No step holds a lock across Keycloak calls: (a) and (c) are guarded by unique indexes and conditional updates, (b) and (d) are idempotent, so any number of instances can run it at once. A generated key rotates every `auth.client-keys.rotation-days` (90); once a day every client is checked against the table and corrected. **Imported keys and the provisioning key are not rotated automatically**: from `auth.client-keys.warning-days` (14) before their date GroundUp warns daily, the health check is Degraded and the page flags them; past the date they keep signing (an outage is worse than an overdue key).

**Administration** (`IClientKeyAdministrationService`, System Admins only, checked in the service; `SystemClientKeysController`, `/api/system/client-keys`):

| Endpoint | What it does |
|---|---|
| `GET` | Every key (Retired ones included) with its public key, whether a rotation is in progress, the last check, and `needsReplacement` on keys a person must replace |
| `POST /rotate` `{ immediately }` | Rotates now, inline for up to a minute (the background run finishes a step a client could not take). `immediately` (a compromised key) removes the old key without the grace period; a sign-in in flight on another instance may fail once |
| `POST /import` `{ privateKeyPem }` | A key the deployment supplies: PEM `PRIVATE KEY` (PKCS#8, unencrypted), P-256 or RSA of at least 3072 bits, not already in use; then as Rotate now. 16 KB limit; the key is never logged and never returned |
| `POST /repair` `{ masterAdminUsername, masterAdminPassword, replaceProvisioningKey, immediately }` | After setup, what the setup step `keycloak-bootstrap` does: signed in once to Keycloak's master realm (the credentials used for this request only), every client gets the current keys, and on request the provisioning client a new key (the old one stays on it until the next repair, or goes at once with `immediately`). The way back when the API cannot sign in to fix the clients itself (a database restored from an older backup, a client changed by hand, a changed master key), and the only way to replace the provisioning key |

Rotate now and import are refused (`409 CONFLICT`) while a New key exists or before Keycloak is set up. The setup wizard and the repair share `KeycloakClientsConfigurator` (GroundUp.Services). Project Tracker's System › **Sign-in keys** page shows all of this.

**Health** (`client-keys`, `ClientKeysHealthCheck`, from the table only, so polling never calls Keycloak): Healthy before Keycloak is set up or when all is well; **Unhealthy** with no Active key (no sign-in works); **Degraded** when a rotation has stayed on a step for `ClientKeyRotationStuckMinutes` (60), when clients were behind at the last check, or when a key a person must replace is near or past its date. Clients behind is Degraded rather than Unhealthy on purpose: the table cannot tell a brief outage of Keycloak or one realm from keys out of step, and restarting the API fixes neither.

**PAR and Keycloak 26.3.** A pushed `prompt=create` is ignored, so a sign-up's URL also carries `prompt=create` next to `request_uri` (it only chooses the form; the pushed request says the same). A refused assertion at the PAR endpoint is `401 invalid_request`. A request put in the URL to a client that requires PAR is sent back to the redirect URI with `error=invalid_request`. A failed push stops the sign-in with `502 IDP_ERROR` before anything is stored or redirected.
## Roles (GU-95)

**Endpoints** (under `/api`, at the current scope: roles owned there and above are listed, others are `404`; GU-105):

| Endpoint | Permission |
|---|---|
| `GET /api/roles`, `GET /api/roles/{id}` | `auth.roles.read` |
| `POST /api/roles` (`{ name, description, roleType, assignableLevelKey? }`), `PUT /api/roles/{id}` (`{ name, description }`) | `auth.roles.create` (POST), `auth.roles.update` (PUT) |
| `DELETE /api/roles/{id}` | `auth.roles.delete` |
| `GET /api/roles/default` | `auth.roles.read` |
| `PUT /api/roles/{id}/default`, `DELETE /api/roles/default` | `auth.roles.update`, plus the right to grant the role (set only) |

Each role in a response has `isDefault`, `policyCount` (GU-97), `activeMemberCount` and `pendingMemberCount` (GU-97d). The list is ordered by name unless sorted (see "Lists and Permission Refusals") and has the usual pagination headers.

**Member counts are counted on read.** The counts are distinct people holding the role from any source, by membership status (Pending counts open invitations to the role; Inactive is not counted). They are computed in the list query with the existing indexes (`UserRole.RoleId`, `Membership (ScopeId, Status)`), at most a page of roles at a time. No counter is stored on the role: about eight paths grant or remove roles, and every membership status change moves people between the counts, so a stored counter would drift. If it is ever measured slow, add a cache or a rebuildable summary table.

**Role members.** `GET /api/roles/{id}/members` lists the Active and Pending members holding the role, with the members list's fields (`TenantMemberDto`). It needs `auth.members.read` and `auth.roles.read`; another tenant's role is `404`. Adding and removing use `POST`/`DELETE /api/members/{userId}/roles/{roleId}`.

**Rules:**
- Names are trimmed and unique within the tenant ignoring case (a unique index on `lower("Name")`, so two racing requests cannot both win): `409 ROLE_NAME_TAKEN`.
- `roleType` is `Application` (the default) or `Custom`. `System` is refused with `400`.
- The built-in Admin roles (`IsSystem`, one per level, owned at System) cannot be renamed, changed, deleted or made the default role: `409 ROLE_IS_BUILT_IN`.
- Only an unused role can be deleted: `409 ROLE_IN_USE`, with the reasons in `errors` (members hold it, pending or expired invitations or active join links grant it, or it is the default role). Revoke or reassign those first. A role's policy links go with it. A grant made while the delete runs makes the delete fail; the database refuses to delete a role that is still referenced.
- A role owned above the current scope is listed with `isInherited: true` and is read-only here (403). The System Admin role is listed only at System.
- Create, update, delete and default-role changes publish `EntityCreatedEvent`, `EntityUpdatedEvent` and `EntityDeletedEvent` of `RoleDto` when an event bus is registered.

**Default role.** Each tenant can have one default role (`Tenant.DefaultRoleId`): one of its roles, a tenant above it or System's, assignable at the Tenant level (GU-105). It goes only to Active members. People who join the default tenant by signing in or signing up, and former members who rejoin, get it with source `DefaultRole`. It replaces the `auth.application.default-role` setting, which held a role name; there is no System-wide default role any more.

**Check tenant roles by permission, not by name.** Roles can be renamed, so application code should check permissions (`[RequiresPermission]`, `IPermissionService`). The built-in Admin roles are found by flag and level, not by name.

`AddGroundUpAuth` registers `IRoleService` with `AddAuthorized`, like the services above.

## Policies and Permissions (GU-96)

A role grants permissions through policies: Role → Policy → Permission. A **permission** is a key defined by the module that checks it (`auth.members.read`, `settings.read`); the catalogue is global and read-only from a tenant. A **policy** is a named set of permissions owned at a scope, usable by roles at that scope and below (GU-105). A role can have several policies, and a policy can be used by several roles. The built-in Admin roles need no policies: they pass every permission check at their scope, and a System Admin everywhere.

**Endpoints** (under `/api`, at the current scope; a policy or role not owned there or above is `404`):

| Endpoint | Permission |
|---|---|
| `GET /api/permissions` (paged, `FilterParams`; GU-97d), `GET /api/permissions/modules`, `GET /api/permissions/resources?module=` (filters `module`, `resource`, `accessLevel`, several `key`s; each permission carries its `resource`, `accessLevel` and `requires`, GU-118) | `auth.permissions.read` |
| `GET /api/policies`, `GET /api/policies/{id}` | `auth.policies.read` |
| `POST /api/policies` (`{ name, description, permissionKeys?, deniedPermissionKeys? }`), `PUT /api/policies/{id}` (`{ name, description }`), `PUT /api/policies/{id}/permissions` (`{ permissionKeys, deniedPermissionKeys? }`, replaces the set), `DELETE /api/policies/{id}` | `auth.policies.create` (POST), `auth.policies.update` (both PUTs), `auth.policies.delete` (DELETE) |
| `GET /api/members/{userId}` (one member), `GET /api/members/{userId}/permissions` (explanation, GU-103) | `auth.members.read`; the explanation also `auth.permissions.read` |
| `GET /api/roles/{id}/policies`, `GET /api/roles/{id}/permissions` | `auth.roles.read` |
| `POST /api/roles/{id}/policies/{policyId}` (201, or 200 when already attached), `DELETE /api/roles/{id}/policies/{policyId}` | `auth.role-policies.create` (attach), `auth.role-policies.delete` (detach) |

`GET /api/roles/{id}/permissions` lists each key with the policies that allow it (`grantedBy`) and those that deny it (`deniedBy`, GU-103); for a built-in Admin role it returns `allPermissions: true`. `GET /auth/me` also returns the caller's `permissions` at the current scope (denied keys left out), `deniedPermissions`, or `allPermissions: true` for a System Admin or an Admin there. Clients use it to hide actions (a key is usable when it is not denied and is listed or `allPermissions` is true); the server still checks every request.

**Rules:**
- Policy names are trimmed and unique within the tenant ignoring case (`409 POLICY_NAME_TAKEN`, enforced by a unique index).
- Keys must exist in the catalogue. **System-only keys** (a definition marked `SystemOnly`; none exists today, GU-118) can be put only in a policy owned at System, and such a policy can be attached only to a role assigned at System. Both give `400`.
- A policy used by a role cannot be deleted (`409 POLICY_IN_USE`, naming the roles). Detach it first. The database refuses the delete too, so a role attached while a delete runs makes it fail.
- The built-in Admin roles' policies cannot be changed (`409 ROLE_IS_BUILT_IN`).

**Escalation guard.** A caller who is neither a System Admin nor an Admin at or above the scope can only grant permissions they hold themselves, measured where their right was found (GU-105):
- adding permissions to a policy (only the keys being added are checked; keeping or removing keys is not)
- creating a policy with permissions
- attaching a policy to a role (every allowed permission of the policy)
- granting a role to a member, creating an invitation or join link for it, or making it the default role (every allowed permission of the role). The acceptance of an invitation or join link re-checks it for its creator.

Lifting a Deny can grant again, so it is held to the same rule (GU-103): removing a Deny from a policy or turning it into an Allow, detaching a policy that denies keys, and removing a role (or a member) whose policies deny keys all need the caller to hold the denied keys. The check is conservative: a key denied elsewhere as well is still checked. Adding a Deny, removing an Allow, and deleting a role are never refused by the guard (a role that anyone holds cannot be deleted anyway). A refusal is `403 PERMISSION_NOT_HELD` with the missing keys in `errors`. Grants the system makes itself (the Admin of a new organization or project, the default role at sign-in) are not checked.

**Cache.** Resolved permissions are cached per user and scope (`PermissionCacheTtlMinutes`). Every change to a policy's permissions, a role's policies, or a policy delete bumps the owner scope's permission version (`PermissionCacheVersions`); entries carry the versions of their whole chain, so every user at the owner scope and below gets the change on their next request, without signing in again. This does not need an event bus. Granting or removing a role, and a membership ending, evict that user's entry and bump the user's version, so their entries for other tenants reload too (GU-103). It holds for the instance that made the change; other instances see it when their cached entries expire, until the distributed cache (GroundUp.Caching with Redis, GU-47): a new Deny can take up to the TTL to apply on another instance.

Changes publish `EntityCreatedEvent`/`EntityUpdatedEvent`/`EntityDeletedEvent` of `PolicyDto`, created and deleted events of `RolePolicyDto`, and created, updated (effect changed) and deleted events of `PolicyPermissionDto`, when an event bus is registered.

### Allow and Deny (GU-103)

Each permission of a policy has an **effect**, Allow or Deny, as in an AWS IAM policy statement (`PolicyPermission.Effect`; JSON `0` Allow, `1` Deny). A policy has one effect per key. The rule, in `PermissionEvaluator` (the checks and the explanation use the same code):

1. A **System Admin** is allowed everything and never restricted, like the AWS root user. It stays the way to repair a tenant.
2. An explicit **Deny wins** over any Allow, from any policy or role.
3. A holder of a scope's built-in **Admin** role is allowed every key that is not denied at that scope.
4. A Deny at a scope does **not restrict that scope's own Admins**: they could remove it anyway. It does restrict everyone else, including a parent tenant's Admin whose rights reach the scope.
5. Without an Allow (or an Admin role) the key is **not held** (implicit deny).

**The check at a scope (GU-105).** `HasPermissionAtScopeAsync(user, key, scope)` counts the scope and its ancestors for as long as each level inherits roles (see **Scoped Access**); `HasPermissionAsync` and `[RequiresPermission]` check the current scope. A Deny anywhere among the counted scopes refuses, even when a scope below allows (a parent's Deny cannot be overridden below). Otherwise an Allow, or an Admin role, at any counted scope allows. `HasPermissionForTenantAsync` is gone.

**Cost.** A check costs the same whatever the number of tenants or projects; only the chain's depth matters, and not much:
- The grants of a user over the counted scopes are read in one query (`IUserRoleRepository.GetScopedGrantsAsync`: role, policy, key, effect).
- A scope's chain is read through `IScopeChainService` (the tenant part in one recursive query, `ITenantAncestryQuery`; one query per other level) and cached for 15 minutes.
- At a tenant: 3 queries cold (System Admin, chain, grants), 1 warm (System Admin), at any depth. At a project under a tenant 4 deep: 4 cold, 1 warm. Query-count tests hold this.
- Entries carry the version of every scope of their chain, so a change in a parent makes them reload without walking the children.

**Explaining the outcome.** `GET /api/members/{userId}/permissions` lists every catalogue permission (System-only keys left out) for a member of the current scope: `effect` (Allowed 0, Denied 1, NotGranted 2), `reason` (`SuperAdmin` 0 for a System Admin, `TenantAdmin` 1 for a scope's Admin, Policy 2, None 3; the API keeps these names, and the web console shows "System Admin" and "{role} of {scope}") and `sources` (scope, role, policy, effect, and `applies`: false for a Deny that does not count because the user is Admin at its scope). `?level=&scope=` (or `?tenantId=`) explains a scope at or below the current one; any other scope is `404`. The rows are built and paged in memory from one catalogue read, so a page costs a fixed number of queries. `GET /api/members/{userId}` returns one member (for the page header and a Pending member's notice: their roles have no effect until they accept).

`AddGroundUpAuth` registers `IPolicyService` with `AddAuthorized`, like the services above.

## Permission Keys (GU-118)

**One convention, as AWS.** A key is `{module}.{resource}.{operation}`, or `{module}.{operation}` for a module with one resource (`settings.read`). The operations are `read`, `create`, `update` and `delete`; a verb outside them (`assign`, `delegate`, `revoke`) needs its reason in `PermissionConvention.ExtraVerbs`. Operations are discrete and never implied: `update` does not allow `read`, and there are no `manage` or `write` keys. `PermissionConvention` (`GroundUp.Auth.Core.Permissions`) is the one rule; the build fails on a key that breaks it.

**Access levels.** Every permission has one: **Read**, **Write** or **Permissions management** (`assign`, `delegate`, and every change to a policy or to the policies a role holds). The policy editor groups and selects by it; the permission check never reads it.

**Definitions.** A module or an application declares each permission as a `PermissionDefinition` in an `IPermissionDefinitionProvider` and registers it with `AddPermissionDefinitions<T>()` (the framework's own, `AuthPermissionDefinitions` and `SettingsPermissionDefinitions`, are registered by `AddGroundUpAuth`). A definition has a Name (40 characters at most), a Description (what it allows, where it shows, what it does not include, what it is used with), a TranslatorNote (context for translators and LLMs; not stored), its access level and the keys it `Requires`. `Requires` is advice for the editor (a warning, never a block); the check ignores it. Tests fail a definition without its texts, a key nothing enforces, and a provider that breaks the convention.

**At runtime.** `PermissionCatalog` (Auth.Core) merges every provider. `DefaultPermissionSeeder` adds missing rows, updates the text and metadata of present ones (keys and ids never change) and logs, once, stored keys no definition lists; it deletes nothing, so a development database from before GU-118 is reset. `PermissionCatalogStartupValidator` stops the application naming every problem in the catalogue. System-only keys are the definitions marked `SystemOnly`; none exists today.

**The keys** (30): `auth.roles.read`, `create`, `update`, `delete`, `assign`; `auth.role-policies.create`, `delete`; `auth.members.read`, `create`, `delete`; `auth.invitations.read`, `create`, `update`, `revoke`; `auth.joinlinks.read`, `create`, `update`, `revoke`; `auth.scopes.delegate`; `auth.policies.read`, `create`, `update`, `delete`; `auth.permissions.read`; `settings.read`, `update`, `delete`, `below.read`, `below.update`, `below.delete`. A key is added when something enforces it (nothing guards users or tenants today, so those keys do not exist).

## Lists and Permission Refusals (GU-98)

**List pipeline.** `query.ToPagedListAsync(filterParams, projection, options)` (in `GroundUp.Repositories`) runs filters, search, sorting, count and paging on the entity, then the projection on the page's rows; EF translates it all to SQL. `BaseRepository.GetAllAsync` uses the same pipeline, and `GetAllAsync<TResult>(filterParams, queryShaper, projection, options)` is the projected overload (`BaseTenantRepository` adds the tenant filter before the shaper).

`ListQueryOptions<TEntity>` holds:
- `Fields`, a `ListFieldMap<TEntity>`: the names callers use (usually the DTO's), each mapped to an expression over the entity, for sorting, filtering or both, plus the search fields. A field can be a navigation (`ut => ut.User.Email`), a subquery or a computed value. Names are case-insensitive; any other name is ignored, not refused. Without a map, names are entity property paths and the search covers every string property.
- `DefaultOrder`, used when `sortBy` is empty or names no allowed field.
- `TieBreaker`, a unique key appended to every order so pages never overlap or skip rows.

Enum values are accepted as the number or the name (`2` or `Revoked`). A value that cannot be parsed skips that filter.
**An empty value means "no value" (GU-92B).** In `filters[f]=` or among `multiValueFilters[f]`, an empty value (or one of whitespace) matches null, and for a text field also `""`; with other values it combines by OR, so `multiValueFilters[assigneeId]=&multiValueFilters[assigneeId]={id}` is "unassigned or that person". A field that can never be empty (a plain number or enum) matches nothing for it. Contains, starts-with, ends-with, min and max ignore an empty value. This is in `ExpressionHelper`, so it holds for a `ListFieldMap` field and for a property path.
**Nested properties.** A field may be a navigation (`m => m.User.Email`) or, without a map, a dot path (`User.Email`); every filter kind and the sort work on it, translated by EF to a join (`NestedListFilterTests`).

**Every list endpoint takes `FilterParams`** and declares the fields it allows with a `ListFieldMap`, so every table can be sorted, filtered, searched and paged. A list's repository passes its base query (tenant and status conditions) and a projection to the pipeline; it does not order or page by hand.

**Admin lists.** `GET /api/members`, `/api/invitations`, `/api/join-links`, `/api/roles` and `/api/policies` take `FilterParams` (`sortBy=email desc`, `filters[status]=Pending`, `multiValueFilters[status]=...`, `searchTerm=...`, `pageNumber`, `pageSize`):

| List | Sort | Filter | Search | Default order |
|---|---|---|---|---|
| Members | `email`, `displayName`, `status` | `email`, `displayName` (nested, `User.*`), `status` | email, display name | email |
| Invitations | `email`, `roleName`, `status`, `expiresAt`, `createdAt` | `status`, `roleId` | email | newest first |
| Join links | `roleName`, `status`, `useCount`, `expiresAt`, `createdAt` | `status`, `roleId` | role name | newest first |
| Roles | `name`, `roleType`, `policyCount`, `activeMemberCount`, `pendingMemberCount` | `roleType`, `isSystem` | name, description | name |
| Role members (`/api/roles/{id}/members`) | `email`, `displayName`, `status` | `email`, `displayName`, `status` | email, display name | email |
| Permission catalogue (`/api/permissions`) | `name`, `key`, `module` | `module` | name, key, description | module, then key |
| Policies | `name`, `roleCount`, `permissionCount` (allowed keys), `deniedCount` | none | name, description | name |
| Member permissions (`/api/members/{userId}/permissions`, GU-103) | `key`, `name`, `module`, `effect` | `module`, `effect` (several with `multiValueFilters[effect]`) | key, name | module, then key |

`status` is the status the list shows: an invitation past its expiry is Expired even though it is stored as Pending, and a link past its expiry or use limit is Expired or UsedUp. Sorting by `status` follows the enum's numeric order. The service and repository list methods take `FilterParams` (they took `PaginationParams` before; SDK callers pass a `FilterParams`).

**Permission refusals.** When the authorization proxy refuses a call, the 403 says why:

| Refusal | `errorCode` | `errors` | Message |
|---|---|---|---|
| `[RequiresPermission]` keys not held | `PERMISSION_REQUIRED` | the missing keys (all are required) | "You need the permission auth.members.read." |
| not a System Admin (`[RequiresSystemAdmin]`) | `ROLE_REQUIRED` | `System Admin` | "You need the role System Admin." |
| not signed in | `FORBIDDEN` | none | "Forbidden" |

Other 403s (refusals made in service code, such as the role rules) keep their own codes. Clients can show the missing permission instead of a bare 403; the sample web app does.

**Attributed methods return `OperationResult`.** A method with `[RequiresPermission]` or `[RequiresSystemAdmin]` must return `Task<OperationResult>` or `Task<OperationResult<T>>`, so a refusal is always a result, never an exception. `AddAuthorized` throws at registration (and `AuthorizationInterceptor.Create` when called directly) for an interface that breaks the rule, naming the method.
## Errors and Field Errors (GU-92)

Every refusal is an `OperationResult`: `Success = false`, `StatusCode`, `ErrorCode` (`ErrorCodes`, `AuthErrorCodes`), `Message` and `Errors` (detail messages, or the permission keys a refusal names). A failure tied to request fields also carries `FieldErrors`: one `FieldError(Field, Message, Code)` per failure, so a form can show each error under its field without parsing messages. In JSON:

```json
{
  "success": false, "statusCode": 400, "errorCode": "VALIDATION_FAILED", "message": "Validation failed",
  "errors": ["'Email' is not a valid email address."],
  "fieldErrors": [{ "field": "email", "message": "'Email' is not a valid email address.", "code": "EmailValidator" }]
}
```

- **Field** is the path as the request body names it: each segment in System.Text.Json's camelCase (`email`, `options[0].value`, `urlValue`); empty for a rule on the whole request. **Code** is FluentValidation's error code (the validator's name, `NotEmptyValidator`, `MaximumLengthValidator`, ...) or the rule's `WithErrorCode("...")`, passed through as it is. `Errors` keeps the same messages, so a client that ignores `fieldErrors` still shows them.
- **From a validator**: `validationResult.ToFailure<T>(message?)` (`GroundUp.Services.Validation`) gives 400 `VALIDATION_FAILED` with the messages and field errors; `BaseService.ValidateAsync` uses it, and so does every GroundUp service that runs a validator itself. Pass a message to keep a specific one (the auth services keep their first failure's message).
- **From business logic**: `OperationResult<T>.FieldFailure("customerId", "The customer is not in this organization.", "CustomerNotFound")`, 400 by default (a status and an error code can be given).
- **Passing a failure on**: `inner.AsFailure<T>()` (or `AsFailure()` to the non-generic result) returns the same failure as another result type, with the status, codes, message, errors and field errors. Use it instead of copying the properties, which would drop what the copy does not name; GroundUp itself has no hand-written copies left. Calling it on a success throws `InvalidOperationException`.
- Exceptions do not carry field errors; the exception middleware's responses are unchanged.
- The sample web app reads them in `ApiError.fieldErrors`; `fieldErrorsFor(error, fields)` places the first message for each form field and returns the rest, which `ErrorPanel` lists with their field (`placedFields` leaves out those a form shows).

## Logs and Traces (GU-123)

GroundUp's code logs through `ILogger<T>`; there is no logging wrapper of GroundUp's own. `ILogger<T>` is the swappable layer, and it also carries the logs of ASP.NET Core and EF Core.

**Context on every line and span.** GroundUp's packages add their context with log scopes and span tags, so it reaches any logging provider, not only Serilog:

| Where | Log properties | Span tags |
|---|---|---|
| `CorrelationIdMiddleware` (GroundUp.Api) | `CorrelationId` (from `X-Correlation-Id`, or new) | `groundup.correlation_id` |
| `RequestScopeResolutionMiddleware` (auth module) | `UserId`, `TenantId`, `ScopeKey` (the scope header, else the token's default scope, else `tenant:{id}`; unknown fields left out) | `groundup.user_id`, `groundup.tenant_id`, `groundup.scope_key` |
| `InProcessEventBus` | | `publish {Event}` and `handle {Handler}` spans (source `GroundUp.Events`); a failed handler is an `Error` span |
| `BackgroundRun` (the auth flow state sweeper, the seeders, the startup migration) | `BackgroundRun`, and a `CorrelationId` of its own | a span per run (source `GroundUp.Background`) |

`ICorrelationContext` (Core, async-local) gives the current correlation ID to any layer, inside a request or a background run, with or without the API module. `HttpContext.Items["CorrelationId"]` is still written for applications that read it. Each request's context is its own, so two tabs in two scopes never mix.

**No personal data.** Log statements name IDs, never email addresses, names or tokens; `LogTemplateRulesTests` checks every log template in `src/` and `apps/` (three development-only `AcceptUrl` lines are allowed, each with its reason in the test). Request logs and spans hold the path and route, never the query string (the sign-in callback's `code`, Keycloak's `?email=`): `url.query` is removed from request spans and `url.full` of outgoing calls loses its query.

**`GroundUp.Observability` (optional).**
- `builder.AddGroundUpObservability(o => o.ServiceName = "...")`: Serilog with defaults (Information; `Microsoft`, EF Core and `System.Net.Http` at Warning), overridden by the `Serilog` configuration section; readable console output in Development and compact JSON elsewhere. An `ILogEventSink` registered in services is written to as well (the sample's tests capture events this way). Each host gets its own logger (`preserveStaticLogger`), so test hosts in one process do not share sinks.
- `GroundUp:Observability:LogFile` adds a JSON log file (relative to the content root, one file a day, three kept). `OTEL_EXPORTER_OTLP_ENDPOINT` exports logs, traces and metrics over OTLP gRPC; without it nothing is exported.
- Traces: ASP.NET Core (health checks left out), HttpClient, Npgsql (database spans), GroundUp's events and background runs, and the application's own sources (`o.Sources`). Metrics: the built-in ASP.NET Core, HttpClient and runtime ones. OpenTelemetry is pinned to 1.15.x: later versions pull in Microsoft.Extensions packages newer than the .NET 8 framework's, and earlier ones have GHSA-4625-4j76-fww9 (fixed in 1.15.3).
- `app.UseGroundUpRequestLogging()`, between `UseGroundUpMiddleware()` and `UseGroundUpAuth()`: one line per request, `HTTP GET /api/projects responded 200 in 12 ms`, with the correlation ID and (filled by the auth module through `RequestLogContext`) the user, tenant and scope. Server errors are logged at Error, everything else at Information, health checks not at all.

An application with its own logging setup can skip the package; the context above still reaches its provider.

**In the sample.** Development exports to the Aspire Dashboard (`docker-compose.yml`, http://localhost:18888, OTLP on `127.0.0.1:4317`) and writes `apps/ProjectTracker/logs/project-tracker-{date}.json` (git-ignored). The test factories turn both off. TESTING.md Part 15 walks through finding a request by its correlation ID.
