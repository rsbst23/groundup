# GroundUp — Phased Build Plan

This document breaks the GroundUp framework build into iterative phases. Each phase includes what to build, success criteria, and how to manually verify everything works. Take it slow. Validate as you go. Commit after each meaningful milestone.

---

## Phase 0: Environment & Repository Setup

### Goal
Get your development environment fully configured and the empty repository ready.

### Steps

**0.1 — Create the GitHub repository**
1. Go to https://github.com/new
2. Name: `groundup`
3. Visibility: your choice (private recommended during development)
4. Initialize with a README
5. Add a `.gitignore` for Visual Studio / .NET
6. Create the repo

**0.2 — Clone locally**
```powershell
cd C:\repos   # or wherever you keep projects
git clone https://github.com/rsbst23/groundup.git
cd groundup
```

**0.3 — Add the CLAUDE.md and BUILD_PHASES.md**
- Copy the CLAUDE.md and BUILD_PHASES.md files into the root of the repo
- Commit:
```powershell
git add CLAUDE.md BUILD_PHASES.md
git commit -m "Add CLAUDE.md and BUILD_PHASES.md"
git push
```

**0.4 — Verify Docker Desktop**
- Open Docker Desktop and confirm it's running
- Open a terminal and run:
```powershell
docker --version
docker compose version
```
- Both should return version numbers

**0.5 — Start Postgres via Docker**
- Create a `docker-compose.yml` in the repo root (Claude Code can do this, or copy from CLAUDE.md)
- Run:
```powershell
docker compose up -d postgres
```
- Verify Postgres is running:
```powershell
docker compose ps
```
- You should see the postgres container running and healthy
- Commit the docker-compose.yml

**0.6 — Verify Visual Studio 2022**
- Open Visual Studio 2022
- Confirm you have the "ASP.NET and web development" workload installed
- Install the latest .NET 10 SDK if not already installed: https://dotnet.microsoft.com/download/dotnet/10.0 (GU-159 moved everything from .NET 8)
- Verify from terminal:
```powershell
dotnet --version
```
- Should show 8.x.x or 9.x.x

**0.7 — Install Claude Code**
```powershell
npm install -g @anthropic-ai/claude-code
```
- Requires Node.js 18+. If you don't have Node.js:
  - Download from https://nodejs.org (LTS version)
  - Install, then retry the npm command
- After install, authenticate:
```powershell
cd C:\repos\groundup
claude
```
- It will prompt you to log in with your Anthropic account
- Once connected, ask: "What do you know about this project?"
- Claude Code should describe the GroundUp framework from your CLAUDE.md
- Type `/exit` to close Claude Code for now

### Success Criteria
- [ ] GitHub repo exists with CLAUDE.md and BUILD_PHASES.md committed
- [ ] Docker Desktop running, Postgres container healthy
- [ ] `dotnet --version` returns 8.x or 9.x
- [ ] Visual Studio 2022 opens and has ASP.NET workload
- [ ] Claude Code installed and recognizes the project
- [ ] docker-compose.yml committed

### Commit
```powershell
git add -A
git commit -m "Phase 0: Environment setup complete"
git push
```

---

## Phase 1: Solution Structure & Core Types

### Goal
Create the solution file, the initial project files with correct references, and the foundational types in GroundUp.Api.Core. Everything compiles. No business logic yet.

### What to Build

**1.1 — Create the solution and projects**

Open Claude Code in the repo:
```powershell
cd C:\repos\groundup
claude
```

Ask Claude Code to create:
- `groundup.sln`
- `src/GroundUp.Api.Core/GroundUp.Api.Core.csproj` — class library, net8.0, zero external dependencies
- `src/GroundUp.Events/GroundUp.Events.csproj` — class library, references Api.Core
- `src/GroundUp.Api.Data.Abstractions/GroundUp.Api.Data.Abstractions.csproj` — class library, references Api.Core
- `src/GroundUp.Api.Repositories/GroundUp.Api.Repositories.csproj` — class library, references Api.Core, Api.Data.Abstractions, Events
- `src/GroundUp.Api.Data.Postgres/GroundUp.Api.Data.Postgres.csproj` — class library, references Api.Core, Api.Data.Abstractions, Api.Repositories (EF Core + Npgsql packages)
- `src/GroundUp.Api.Services/GroundUp.Api.Services.csproj` — class library, references Api.Core, Api.Data.Abstractions, Events (FluentValidation package)
- `src/GroundUp.Api/GroundUp.Api.csproj` — class library (NOT web project), references Api.Core, Api.Services
- `apps/ProjectTracker/ProjectTracker.Api/ProjectTracker.Api.csproj` — web project (ASP.NET Core), references ALL of the above
- `tests/GroundUp.Api.Tests.Unit/GroundUp.Api.Tests.Unit.csproj` — xUnit test project
- `tests/GroundUp.Api.Tests.Integration/GroundUp.Api.Tests.Integration.csproj` — xUnit test project

**Verification after 1.1:**
```powershell
dotnet build groundup.sln
```
Should compile with zero errors (projects are mostly empty at this point).

**Commit:**
```powershell
git add -A
git commit -m "Phase 1.1: Solution structure with all core projects"
git push
```

**1.2 — Build GroundUp.Api.Core types**

Ask Claude Code to create:
- `BaseEntity` (abstract, Guid Id only)
- `IAuditable` interface (CreatedAt, CreatedBy, UpdatedAt, UpdatedBy)
- `ISoftDeletable` interface (IsDeleted, DeletedAt, DeletedBy)
- `ITenantEntity` interface (Guid TenantId)
- `ICurrentUser` interface (Guid UserId, string? Email, string? DisplayName)
- `ITenantContext` interface (Guid TenantId)
- `ICorrelationContext` interface (string CorrelationId)
- `OperationResult<T>` with static factory methods (Ok, Fail, NotFound, BadRequest, Unauthorized, Forbidden)
- Typed exception hierarchy: `GroundUpException`, `ForbiddenAccessException`, `NotFoundException`, `ConflictException`, `ValidationException`, `BusinessRuleException`
- `PaginationParams` (PageNumber, PageSize with MaxPageSize guard, SortBy)
- `FilterParams` extending PaginationParams (Filters, ContainsFilters, MinFilters, MaxFilters, MultiValueFilters, SearchTerm)
- `PaginatedData<T>` (Items, PageNumber, PageSize, TotalRecords, TotalPages)
- `ErrorCodes` static class

**Verification after 1.2:**
```powershell
dotnet build groundup.sln
```
Zero errors. Open Visual Studio, explore the types, make sure they look right.

**Commit:**
```powershell
git add -A
git commit -m "Phase 1.2: Core types - BaseEntity, OperationResult, FilterParams, exceptions, interfaces"
git push
```

### Success Criteria
- [ ] `dotnet build groundup.sln` compiles with zero errors
- [ ] Solution opens in Visual Studio 2022 and shows all projects
- [ ] Project references are correct (check in Solution Explorer → Dependencies)
- [ ] GroundUp.Api.Core has zero NuGet package dependencies
- [ ] All core types have XML doc comments
- [ ] Typed exception hierarchy in place

---

## Phase 2: Event Bus

### Goal
Build the IEventBus abstraction and in-process implementation.

### What to Build

**2.1 — Event types and interfaces**
- `IEvent` interface
- `IEventBus` interface
- `IEventHandler<T>` interface
- `BaseEvent` abstract record implementing IEvent
- `EntityCreatedEvent<T>`, `EntityUpdatedEvent<T>`, `EntityDeletedEvent<T>`

**2.2 — InProcessEventBus implementation**
- Uses DI to resolve all `IEventHandler<T>` for a given event type
- Calls handlers sequentially (for now)
- Catches and logs handler failures without blocking the publisher

**2.3 — DI registration**
- `AddGroundUpEvents()` extension method that registers InProcessEventBus

**Verification:**
```powershell
dotnet build groundup.sln
```
Write a simple unit test that publishes an event and verifies a handler receives it.

**Commit:**
```powershell
git add -A
git commit -m "Phase 2: Event bus - IEventBus, InProcessEventBus, entity lifecycle events"
git push
```

### Success Criteria
- [ ] `dotnet build` passes
- [ ] Unit test: publish EntityCreatedEvent → handler receives it
- [ ] Unit test: handler failure doesn't throw back to publisher

---

## Phase 3: Base Repository & Data Layer

### Goal
Build BaseRepository with full CRUD, filtering, sorting, paging, and soft delete support. Wire up EF Core with Postgres. Get the Sample app running with Swagger showing endpoints. This is the largest phase.

### What to Build

**3.1 — Repository interfaces in Data.Abstractions**
- `IBaseRepository<TDto>` — GetAllAsync, GetByIdAsync, AddAsync, UpdateAsync, DeleteAsync
- `IUnitOfWork`
- `IDataSeeder` — interface for reference data seeding on startup

**3.2 — ExpressionHelper in Repositories**
- Port the existing ExpressionHelper logic for dynamic filtering and sorting
- `BuildPredicate`, `BuildContainsPredicate`, `BuildRangePredicate`, `BuildDateRangePredicate`, `ApplySorting`

**3.3 — BaseRepository in Repositories**
- Generic CRUD with queryShaper hooks
- Filtering, sorting, paging via FilterParams
- Soft delete awareness (ISoftDeletable check)
- CSV/JSON export
- Mapperly integration (add Mapperly NuGet package)

**3.4 — BaseTenantRepository in Repositories**
- Extends BaseRepository
- `where TEntity : BaseEntity, ITenantEntity` constraint
- Auto-filters by ITenantContext.TenantId
- Tenant enforcement on Update/Delete

**3.5 — EF Core setup in Data.Postgres**
- `GroundUpDbContext` base class
- SaveChanges interceptor for IAuditable fields
- SaveChanges interceptor for ISoftDeletable (convert delete to soft delete)
- Global query filter for ISoftDeletable
- UUID v7 default value generation
- Postgres-specific unique constraint detection
- Data seeder runner (discovers and runs IDataSeeder implementations on startup)
- `AddGroundUpApiPostgres(connectionString)` extension method

**3.6 — BaseService in Services**
- Generic pass-through CRUD wrapping a repository
- FluentValidation pipeline (auto-discover validators, run before repo calls)
- Entity lifecycle event publishing via IEventBus
- `AddGroundUpApi()` extension method

**3.7 — BaseController and Middleware in Api**
- Generic CRUD endpoints (GET all, GET by id, POST, PUT, DELETE)
- OperationResult → ActionResult conversion
- ExceptionHandlingMiddleware with typed exception mapping
- CorrelationIdMiddleware (generate/read X-Correlation-Id, flow through logs)
- Health check wiring (AddGroundUpHealthChecks)
- API versioning setup
- Pagination response headers (X-Total-Count, X-Page-Number, etc.)
- `AddGroundUpApiControllers()` extension method

**3.8 — Sample app wired up**
- Create a test entity: `TodoItem` (Title, Description, IsComplete, DueDate) — just for validation purposes
- TodoItemDto, TodoItemMapper (Mapperly)
- Wire up in Sample's Program.cs:
  - AddGroundUpApi()
  - AddGroundUpApiPostgres(connectionString)
  - AddGroundUpEvents()
  - AddGroundUpHealthChecks()
  - Swagger setup
  - Middleware pipeline (correlation ID, exception handling)
- EF migration for TodoItem table
- docker-compose has Postgres running

### Manual Verification

**Start the stack:**
```powershell
docker compose up -d postgres
cd apps/ProjectTracker/ProjectTracker.Api
dotnet run
```

**Open Swagger:**
- Navigate to `https://localhost:{port}/swagger`
- You should see TodoItem CRUD endpoints

**Test in Swagger:**
1. POST /api/todoitems — create a todo item → should return 201 with the created item and a GUID id
2. GET /api/todoitems — should return the item you created, wrapped in PaginatedData
3. GET /api/todoitems/{id} — should return the specific item
4. PUT /api/todoitems/{id} — update the title → should return 200
5. DELETE /api/todoitems/{id} — delete → should return 200
6. GET /api/todoitems — should be empty (or show IsDeleted=true if TodoItem implements ISoftDeletable)

**Test filtering:**
- Create 5+ todo items with different titles
- GET /api/todoitems?Filters[Title]=MyTodo → should filter
- GET /api/todoitems?SortBy=Title → should sort
- GET /api/todoitems?PageSize=2&PageNumber=1 → should page

**Test correlation ID:**
- Check response headers for X-Correlation-Id
- Send a request with X-Correlation-Id header → response should echo same ID

**Test health checks:**
- GET /health → should return healthy
- GET /ready → should return healthy

**Verify database:**
- Connect to Postgres (use pgAdmin, DBeaver, or VS extension):
  - Host: localhost, Port: 5432, User: groundup, Password: groundup_dev, DB: groundup
- Check that the TodoItems table exists and has the expected columns
- Check that IDs are GUIDs, not integers

### Success Criteria
- [ ] `dotnet build` passes
- [ ] Sample app starts without errors
- [ ] Swagger UI loads and shows endpoints
- [ ] CRUD operations work end-to-end through Swagger
- [ ] Filtering, sorting, and paging work
- [ ] IDs are GUIDs in the database
- [ ] If TodoItem implements IAuditable: CreatedAt is auto-set on create, UpdatedAt on update
- [ ] Postgres is the real database (not InMemory)
- [ ] Correlation ID appears in response headers
- [ ] Health check endpoints return healthy
- [ ] Pagination headers present in list responses

### Commits (commit after each sub-step)
```powershell
git add -A && git commit -m "Phase 3.1: Repository interfaces and IDataSeeder"
git add -A && git commit -m "Phase 3.2: ExpressionHelper for dynamic filtering"
git add -A && git commit -m "Phase 3.3: BaseRepository with CRUD, filtering, paging"
git add -A && git commit -m "Phase 3.4: BaseTenantRepository with tenant isolation"
git add -A && git commit -m "Phase 3.5: EF Core Postgres setup with interceptors and data seeding"
git add -A && git commit -m "Phase 3.6: BaseService with validation and events"
git add -A && git commit -m "Phase 3.7: BaseController, middleware, health checks, correlation ID"
git add -A && git commit -m "Phase 3.8: Sample app with TodoItem - end-to-end working"
git push
```

---

## Phase 4: Testing Foundation

### Goal
Set up unit and integration test infrastructure. Write tests that validate the base classes work correctly.

### What to Build

**4.1 — Unit test infrastructure**
- Add NSubstitute to unit test project
- BaseService unit tests: verify it calls repository methods, runs validation, publishes events

**4.2 — Integration test infrastructure**
- Add Testcontainers.PostgreSql to integration test project
- `CustomWebApplicationFactory` that:
  - Spins up a Testcontainers Postgres instance
  - Replaces the connection string
  - Runs migrations automatically
  - Provides a fresh database per test class
- `BaseIntegrationTest` base class with HttpClient, scope, cleanup
- `TestAuthHandler` for bypassing auth (not needed yet, but scaffold it)

**4.3 — Integration tests for TodoItem CRUD**
- Test: Create a todo item → returns 201 with GUID id
- Test: Get all → returns paginated results
- Test: Get by id → returns the item
- Test: Update → returns updated item
- Test: Delete → item no longer returned by Get
- Test: Filtering by title
- Test: Paging (create 10 items, page size 3, verify page count)
- Test: Sorting
- Test: Correlation ID flows through in response headers

### Manual Verification
```powershell
dotnet test groundup.sln
```
All tests should pass. Integration tests will take a few seconds to spin up Postgres containers.

### Success Criteria
- [ ] `dotnet test` passes all unit tests
- [ ] `dotnet test` passes all integration tests
- [ ] Integration tests use real Postgres (via Testcontainers), not InMemory
- [ ] Tests are independent (can run in any order)
- [ ] Test output shows Testcontainers starting/stopping Postgres

### Commit
```powershell
git add -A
git commit -m "Phase 4: Testing foundation - unit tests, integration tests with Testcontainers"
git push
```

---

## Phase 5: Multi-Tenancy

### Goal
Prove that BaseTenantRepository correctly isolates data by tenant. This is one of the most critical features of GroundUp.

### What to Build

**5.1 — TenantContext implementation**
- `TenantContext` class implementing `ITenantContext`
- For now, reads tenant ID from a header (X-Tenant-Id) or a claim — simple implementation for testing
- Register in DI as scoped

**5.2 — Tenant-scoped test entity**
- Create `Project` entity (Name, Description, TenantId) implementing ITenantEntity, IAuditable
- ProjectDto, ProjectMapper
- ProjectRepository extending BaseTenantRepository
- ProjectService extending BaseService
- ProjectController extending BaseController
- Add to Sample app's Program.cs
- Run migration

**5.3 — Tenant isolation integration tests**
- Test: Create project as Tenant A → Get as Tenant A → returns it
- Test: Create project as Tenant A → Get as Tenant B → returns empty (CRITICAL)
- Test: Create project as Tenant A → Update as Tenant B → returns NotFound (CRITICAL)
- Test: Create project as Tenant A → Delete as Tenant B → returns NotFound (CRITICAL)
- Test: Create projects for Tenant A and Tenant B → Get all as Tenant A → only Tenant A's projects returned

### Manual Verification

**In Swagger:**
1. Set header X-Tenant-Id to a GUID (e.g., `11111111-1111-1111-1111-111111111111`)
2. Create a project
3. Get all projects → should return it
4. Change X-Tenant-Id to a different GUID
5. Get all projects → should return EMPTY — you should NOT see Tenant A's project
6. Create a project under Tenant B
7. Switch back to Tenant A's header → should only see Tenant A's project

This is the most important manual test. If tenant isolation fails, stop and fix it before proceeding.

### Success Criteria
- [ ] All tenant isolation integration tests pass
- [ ] Manual Swagger test confirms cross-tenant data is invisible
- [ ] Tenant ID is stored correctly in the database
- [ ] No way to access another tenant's data through filtering, sorting, or direct ID lookup

### Commit
```powershell
git add -A
git commit -m "Phase 5: Multi-tenancy with BaseTenantRepository and tenant isolation tests"
git push
```

---

## Phase 6: Settings Module

### Goal
Build the hierarchical settings system with cascading resolution.

### What to Build

**6.1 — Settings Core types**
- SettingDefinition entity (Key, DataType, DefaultValue, Description, Group, Category, DisplayOrder, SupportedLevels, UIHints/Options)
- SettingValue entity (SettingDefinitionId, Level, LevelId, Value)
- Settings DTOs
- Setting level enum (System, Tenant, Application, Feature)

**6.2 — Settings data layer**
- Settings repository interfaces
- Settings EF configurations
- Settings DbContext / migrations
- AddGroundUpSettingsPostgres() extension method

**6.3 — Settings service with cascading resolution**
- `ISettingsService.GetAsync<T>(key)` — resolves effective value walking up the cascade
- `ISettingsService.SetAsync(key, value, level, levelId)` — sets value at a specific level
- `ISettingsService.GetAllForScopeAsync(level, levelId)` — returns all settings with effective values for a scope
- Caching layer for resolved settings
- Publish SettingChangedEvent when values change

**6.4 — Settings controllers**
- CRUD for setting definitions (admin)
- Get/Set setting values at different levels
- Get effective settings for current tenant

**6.5 — Wire into Sample app**
- Register settings module
- Create a DefaultSettingsSeeder (IDataSeeder) to seed example setting definitions
- Test cascading: set system-level value, override at tenant level, verify resolution

### Manual Verification

**In Swagger:**
1. Create a setting definition: "MaxUploadSizeMB", DataType=int, Default=50
2. Get effective value (no overrides) → should return 50
3. Set tenant-level value to 100
4. Get effective value for that tenant → should return 100
5. Get effective value for a different tenant → should return 50 (system default)
6. Delete the tenant override
7. Get effective value → should return 50 again

### Success Criteria
- [ ] Cascading resolution works: Feature → App → Tenant → System → Default
- [ ] Settings can start at any level
- [ ] Type-safe retrieval works (GetAsync<int>, GetAsync<bool>, GetAsync<string>)
- [ ] Setting changes publish events
- [ ] Integration tests cover cascading scenarios
- [ ] Settings metadata (groups, categories, UI hints) is persisted and retrievable
- [ ] Data seeder creates initial setting definitions on startup

### Commit
```powershell
git add -A
git commit -m "Phase 6: Settings module with cascading resolution"
git push
```

---

## Phase 7: Notifications Module

### Goal
Build the notification system that other modules (especially Authentication) depend on for sending emails, and eventually SMS and push notifications.

### What to Build

**7.1 — Notifications Core**
- Notification entity (Recipient, Channel, Template, Parameters, Status, RetryCount)
- NotificationChannel enum (Email, SMS, Push, InApp)
- NotificationStatus enum (Pending, Sent, Failed)
- Notification DTOs

**7.2 — Notification service**
- `INotificationService.SendAsync(notification)` — queues or sends a notification
- Template rendering: variable substitution in templates
- In-app notification support: store and query per user, mark as read/unread

**7.3 — Email channel**
- `GroundUp.Notifications.Email` project
- SMTP provider implementation
- SendGrid provider implementation (optional, can be added later)
- Email-specific configuration (from Settings module)

**7.4 — Wire into Sample app**
- Register notification module
- Send a test email via Swagger
- Query in-app notifications

### Manual Verification

**In Swagger:**
1. Send a test email notification via POST endpoint
2. Check that notification is recorded in the database with correct status
3. If SMTP is configured, verify email arrives
4. Create an in-app notification, query it, mark as read

### Success Criteria
- [ ] INotificationService sends email notifications
- [ ] Notification records persisted with status tracking
- [ ] In-app notifications queryable per user
- [ ] Template variable substitution works
- [ ] Integration tests for notification creation and retrieval

### Commit
```powershell
git add -A
git commit -m "Phase 7: Notifications module with email channel"
git push
```

---

## Phase 8: Background Jobs Module

### Goal
Build the background job system for async processing. Needed by Notifications (async email delivery), Authentication (invitation expiration), and other modules.

### What to Build

**8.1 — Background job abstractions**
- `IBackgroundJobService`: EnqueueAsync, ScheduleAsync, RecurringAsync
- `IBackgroundJob` interface

**8.2 — In-process implementation**
- Simple queue using `Channel<T>` with a hosted service consumer
- Job execution with tenant context preservation
- Configurable retry with exponential backoff
- Job failure logging

**8.3 — Wire into Sample app and Notifications**
- Register background jobs module
- Update Notifications to use background jobs for async email delivery
- Create a sample recurring job (e.g., cleanup expired data)

### Manual Verification

**In Swagger:**
1. Trigger a notification that sends via background job
2. Check logs to verify job executed asynchronously
3. Verify recurring job runs on schedule (check logs)

### Success Criteria
- [ ] Fire-and-forget jobs execute asynchronously
- [ ] Scheduled jobs execute after delay
- [ ] Recurring jobs execute on schedule
- [ ] Job failures are logged and retried
- [ ] Notifications use background jobs for delivery
- [ ] Tenant context preserved within job execution

### Commit
```powershell
git add -A
git commit -m "Phase 8: Background jobs with in-process implementation"
git push
```

---

## Phase 9: Authentication Foundation

### Goal
Build the core authentication infrastructure — user/tenant entities, permission system, JWT handling. NOT the Keycloak integration yet.

### What to Build

**9.1 — Auth Core entities and DTOs**
- User, Tenant (with hierarchy), UserTenant junction, Role, Policy, Permission
- Junction tables: RolePolicy, PolicyPermission, UserRole
- TenantInvitation, TenantJoinLink
- All related DTOs
- RequiresPermissionAttribute

**9.2 — Auth data layer**
- Auth repository interfaces, EF configurations, DbContext, migrations
- Auth-specific repositories (UserRepository, TenantRepository, RoleRepository, PermissionRepository)
- Auth data seeders (default system roles, default permissions)

**9.3 — Permission service and enforcement**
- HasPermission, HasAnyPermission, GetUserPermissions with caching
- Permission interceptor (replace Castle.DynamicProxy)
- ICurrentUser and ITenantContext implementations from JWT claims

**9.4 — JWT token service**
- Generate/validate custom JWT tokens
- Dual scheme support

**9.5 — Auth DI registration**
- AddGroundUpAuthentication() and AddGroundUpAuthenticationPostgres()

### Manual Verification
1. Create roles, policies, permissions via Swagger
2. Assign permissions to policies, policies to roles
3. Verify permission checks work on protected service methods

### Success Criteria
- [ ] All auth entities created and migrated
- [ ] Permission hierarchy (Permission → Policy → Role) works
- [ ] Permission checking with caching works
- [ ] [RequiresPermission] enforcement works at service layer
- [ ] JWT token generation and validation works
- [ ] Default roles and permissions seeded on startup

### Commit
```powershell
git add -A
git commit -m "Phase 9: Authentication foundation - entities, permissions, JWT"
git push
```

---

## Phase 10: Keycloak Integration & Auth Flows

### Goal
Integrate with Keycloak and implement all 7 auth flows from the existing GroundUp implementation: New Organization, Invitation, Join Link, Enterprise First Admin, Enterprise SSO Auto-Join, Multi-Tenant Selection, Token Refresh.

### Cross-cutting decisions for Phase 10

These decisions span all sub-phases and should be referenced when writing each spec.

**Multi-tenancy framing.** GroundUp is multi-tenant by default. A single-tenant app is a multi-tenant app with one tenant — typically the seeded system tenant. There is no separate code path. A deployment can run with only standard tenants, only enterprise tenants, or both.

**State parameter is stateful.** OAuth `state` is an opaque GUID id pointing to an `AuthFlowState` row. Provides one-shot replay protection (`ConsumedAt`), revocation visibility, audit trail, and bounded payload size. Cleaner alternative to a signed JWT state because invitations and join links already live in the DB — keeping flow context there is consistent.

**Notifications and BackgroundJobs are stubbed.** Phases 7 and 8 (Notifications, BackgroundJobs) were not built before Phase 10. Phase 10 ships with `IInvitationEmailSender` (default: `LoggingInvitationEmailSender`) and an `IHostedService`-based `AuthFlowState` cleanup sweeper. GU-64 tracks the future swap to Notifications + BackgroundJobs.

**Keycloak is reset.** The existing `docker-compose.yml` Keycloak entry is replaced from scratch — pinned version, dedicated `keycloak` Postgres database, realm import on first boot. No data carried over.

**Default tenant for single-tenant deployments.** A configurable default tenant (resolves to the system tenant if not set) makes single-tenant apps Just Work without ever showing the picker.

**Application domain is a system-only setting.** `auth.application.default-domain` is seeded at the system level. Tenant-specific routing uses `Tenant.Slug` as a subdomain — no cascading needed. The unused `Tenant.CustomDomain` column from Phase 9 is dropped in the 10a migration since enterprise customers wanting their own registrable domain self-deploy a single-tenant instance instead of being served from the shared deployment.

**Login behavior by host (CRITICAL).** If `IHostTenantResolver` returns a tenant, the auth flow is **locked to that tenant** — skip the multi-tenant picker, skip auto-select, skip multi-tenant logic.

| Host | Realm | Picker shown? |
|---|---|---|
| `sampleapp.com` (no resolved tenant) | General realm | Yes if user has 2+ memberships; auto-select if 1; deny if 0 |
| `acme.sampleapp.com` (standard tenant on subdomain) | General realm, flow pinned to acme | No. Non-member of acme is denied. |
| `bigco.sampleapp.com` (enterprise tenant on subdomain) | `Tenant.RealmName` | No. Single tenant context by definition. |

**Authentication state across hosts.** The shared GroundUp deployment serves all tenants under subdomains of a single registrable domain (the configured `auth.application.default-domain`). The cookie writer derives the cookie's `Domain` attribute from that setting — when configured, cookies are scoped to `.{default-domain}` so they share across all tenant subdomains; when empty (single-host single-tenant deployment), cookies are host-only. Cross-registrable-domain handoff is **explicitly out of scope**: enterprise customers who want their own registrable domain self-deploy a single-tenant instance instead of being served from the shared deployment.

**`auth.roles.assign-system` lives in `IUserRoleService`.** All role-assignment writes — including via invitations and join links — route through this single service. No bypassing.

**Settings are operational source of truth; secrets are encrypted in the DB.** GroundUp follows a WordPress-style "configure from the UI" model. The only file/env config is the irreducible bootstrap: database connection string, master encryption key, and a one-time bootstrap admin token. Everything else lives in the settings table. Sensitive settings (`IsSecret=true`) are AES-GCM encrypted at rest using the master key. An optional `ISecretResolver` interface routes `secretref://` values through Azure Key Vault, AWS Secrets Manager, or HSM (no implementations ship in Phase 10). The substrate lands in 10ab; 10b is the first phase that uses it for an actual sensitive value (the Keycloak admin client secret).

**First-run setup wizard.** When `BootstrapState.IsComplete=false`, all routes redirect to `/setup/*` and a one-time bootstrap admin token is the only authentication mechanism. Wizard steps capture app identity, identity-provider URLs, and Keycloak admin bootstrap (Path B: master admin creds passed once, used to provision a service-account client, never persisted), then create the first super admin and exit setup mode. Cannot be re-entered without database manipulation.

### Sub-phase breakdown

Phase 10 is split into sub-phases with separate specs and PRs. Each sub-phase ships independently and keeps PRs at ~10–15 files. Tracked in Jira under epic GU-9; the test console has its own epic, GU-85.

| Sub-phase | Title | Jira |
|---|---|---|
| 10a | Keycloak infra, IdP admin contract, AuthFlowState | GU-37 |
| 10ab | Initial Setup & Secrets Foundation | GU-70 |
| 10b | `GroundUp.Auth.Keycloak` provider implementation | GU-38 |
| 10c | Auth dispatcher, host resolver, cookie writer, basic flows | GU-67 |
| 10d | Invitations, Join Links, `IUserRoleService` | GU-68 |
| 10d-settings | Settings authorization (spec `phase-10d-settings-authorization`) | GU-77 |
| 10t | Test console and the roles, policies and permissions APIs (before 10e) | GU-85, GU-95, GU-96 |
| 10e | Enterprise flows: realm provisioning, first admin, SSO auto-join | GU-69 |

#### Phase 10a — Keycloak infra, IdP admin contract, AuthFlowState (GU-37)

Foundation. No flow logic yet.

- Replace `docker-compose.yml` Keycloak entry: pin version (target 26.x), add a dedicated `keycloak` Postgres database, mount `keycloak/realm.json` import on first boot with default `groundup` realm, client, and redirect URIs.
- Add `IIdentityProviderAdminService` interface to `GroundUp.Auth.Services` (realm CRUD, client management, user provisioning). Interface only.
- Add `AuthFlowState` entity, EF configuration, repository, service interface across `GroundUp.Auth.*` (Core / Data.Abstractions / Repositories / Data.Postgres / Services). Captures FlowType, optional TenantId/InvitationId/JoinLinkId, ReturnUrl, Realm, Nonce, Status (Pending/Consumed/Expired/Failed), CreatedByIp, CreatedByUserAgent, FailureReason. 15-min default expiry, replay-protection via `ConsumedAt`.
- Add `IAuthCookieWriter` abstraction in `GroundUp.Auth.Services` (deferred from Phase 9). Interface only. Cookie writer derives the cookie's `Domain` attribute from `auth.application.default-domain` (no separate config knob).
- Add system-only setting `auth.application.default-domain` to `DefaultAuthSettingsSeeder`.
- Drop the unused `Tenant.CustomDomain` column as part of the 10a migration.
- `IHostedService`-based `AuthFlowState` cleanup sweeper. Migrates to BackgroundJobs in Phase 8 / GU-64.

Verification: Keycloak starts via Docker with realm imported, all interfaces compile, `AuthFlowState` round-trips through repository integration tests, cleanup sweeper deletes expired Pending rows.

#### Phase 10ab — Initial Setup & Secrets Foundation (GU-70)

Bridges 10a and 10b. Lands the secret-management substrate, master-key abstraction, encrypted-at-rest settings, and the WordPress-style first-run setup wizard. Required before 10b ships any sensitive configuration.

- `IMasterKeyProvider` abstraction with default implementation auto-detecting from `GroundUp:MasterKeyPath` (file) → `GroundUp:MasterKey` (env) → fail-fast at startup. 256-bit minimum, validated at boot.
- `IsSecret` column on the settings value table. `ISettingsService` transparently AES-GCM encrypts on save, decrypts on load. Encrypted form is `aes-gcm-v1:{nonce}:{ciphertext}:{tag}` for future rotation.
- API endpoints return redacted markers for secret settings — never plaintext. Plaintext access is service-layer-internal.
- `ISecretResolver` interface for Azure Key Vault / AWS Secrets Manager / HSM routing via `secretref://` prefix. No implementations in 10ab.
- `BootstrapState` entity (singleton row). Bootstrap-mode middleware redirects all non-setup routes to `/setup/*` until setup completes.
- Setup wizard with one-time bootstrap admin token: app identity → identity-provider URLs → Keycloak realm bootstrap (Path B auto-provision) → first super admin. Master admin creds never persist. Token rejected after completion.
- Configuration schema: `GroundUp:DatabaseConnection`, `GroundUp:MasterKey`/`MasterKeyPath`, `GroundUp:BootstrapAdminToken`, optional `GroundUp:Keycloak:BootstrapAdminUsername`/`Password`.

Verification: app refuses to start without a valid master key; settings round-trip through encryption verified by direct DB inspection; bootstrap-mode middleware blocks all non-setup routes; setup wizard provisions Keycloak admin client and stores credentials encrypted; bootstrap token rejected after completion.

#### Phase 10b — `GroundUp.Auth.Keycloak` provider (GU-38)

Implement both identity-provider interfaces. Self-contained — no flow logic. **Depends on 10ab** (KeycloakOptions reads sensitive values from `IsSecret` settings).

- New project `GroundUp.Auth.Keycloak` (referenced from Sample app, NOT from `GroundUp.Auth.Services`).
- Implement `IIdentityProviderService`: code-for-token exchange, token validation, userinfo. HttpClient with Polly retries.
- Implement `IIdentityProviderAdminService`: admin token via the realm-management client (provisioned during 10ab setup), realm CRUD, client CRUD, user provisioning, role extraction from `resource_access` claims.
- `KeycloakOptions` resolved entirely from settings (NOT `appsettings.json`): public-base-url, shared-realm-name, internal-base-url, admin-client-id, admin-client-secret (`IsSecret=true`; removed by GU-143, which signs every client in with the API's keys).
- `KeycloakAdminLinkBuilder` service returning realm-specific deep-link URLs. Hard-coded URL pattern.
- `AddGroundUpAuthKeycloak()` extension method.
- Integration tests against a Testcontainers Keycloak instance.

Verification: code-for-token exchange works against a running Keycloak; realm CRUD round-trips; user provisioning creates a Keycloak user with correct attributes; role extraction reads `resource_access` correctly; admin link builder returns correct URLs for shared and per-tenant realms.

#### Phase 10c — Auth dispatcher, host resolver, cookie writer, basic flows (GU-67)

First user-facing slice. Three of the seven flows go end-to-end.

- `IAuthCookieWriter` implementation honoring `AuthOptions.CookieName/Secure/SameSite` and deriving the cookie's `Domain` attribute from `auth.application.default-domain` (parent-domain cookie when set, host-only when empty).
- `IHostTenantResolver` interface + `HostTenantResolver` implementation in `GroundUp.Auth.Api`. Resolution: incoming Host → if matches `*.{auth.application.default-domain}` strip subdomain and look up by `Tenant.Slug`; otherwise no tenant (general app or unknown host).
- Pre-auth tenant resolution middleware so generic controllers can know the tenant context for non-flow paths.
- `AuthUrlBuilderService` — builds Keycloak authorize URLs with `state` referencing `AuthFlowState` rows.
- `AuthFlowService` — initiates flows (creates `AuthFlowState` rows) and dispatches callbacks based on `FlowType`. Reads host-resolved tenant; if a tenant is resolved, the flow is pinned to it (no picker, no auto-select).
- Flow handlers: New Organization, Multi-Tenant Selection, Token Refresh.
- Cross-subdomain authentication state via parent-domain cookie. (Cross-registrable-domain handoff is out of scope — enterprise customers wanting their own registrable domain self-deploy a single-tenant instance.)
- `AuthController` endpoints: `GET /auth/login`, `GET /auth/register`, `GET /auth/callback`, `GET /auth/me`, `POST /auth/set-tenant`, `POST /auth/refresh`, `POST /auth/logout`.
- Sliding refresh: token reissued and cookie rewritten when past halfway point of lifetime.
- Sample app wiring (minimum: JSON endpoints; HTML/SPA decided collaboratively when this lands).

Verification: new-org flow end-to-end; multi-tenant picker shown only on the general app; standard subdomain pins flow and denies non-members; cross-subdomain cookie sharing works on the same registrable domain; replay attack on consumed `AuthFlowState` returns 410.

#### Phase 10d — Invitations, Join Links, `IUserRoleService` (GU-68)

Adds two more flows plus member management. Spec: `.kiro/specs/phase-10d-invitations-join-links/`; details in ARCHITECTURE.md, "Members, Invitations and Join Links".

- Membership status (`Active`/`Inactive`/`Pending`) replaces `IsActive`; `ExternalUserId` is nullable so an invited person can exist before signing in; role grants record their `Source`.
- Entities `Invitation` (Pending/Accepted/Expired/Revoked, invited email, role, hashed token, expiry) and `JoinLink` (role, hashed token, optional expiry, optional max uses), with EF configurations, migrations and repositories.
- `IUserRoleService` holds the role-grant rules (SuperAdmin, TenantAdmin, `auth.roles.assign`, `IRoleAssignmentRule`) and the last-TenantAdmin and last-SuperAdmin guards. Every flow grants roles through the same rules.
- `IMemberManagementService`, `IInvitationService`, `IJoinLinkService` and the acceptance services, in `GroundUp.Auth.Services`. `TenantAccessRevoker` (`ScopeAccessRevoker` since GU-105) ends access on every removal path.
- `IInvitationEmailSender` with the default `LoggingInvitationEmailSender`. The swap to the Notifications module is tracked by GU-64.
- Flow handlers: Invitation, Join Link. A pending user record is merged into the account that accepts.
- Controllers: `MembersController`, `InvitationsController`, `JoinLinksController` (under `/api`), `InvitationAcceptanceController`, `JoinLinkAcceptanceController` (under `/auth`).
- Enterprise tenants refuse join links; invitations into them arrived with 10e (GU-69 part 2).

Verification: invitation acceptance creates the membership with the correct role; revoked, expired or used invitations and links return 410; a non-SuperAdmin cannot assign SuperAdmin by any path; the invitation email must match; concurrent joins never exceed a link's maximum uses; the Keycloak registration, `login_hint` and forced sign-in pages are checked against a real Keycloak.

#### Phase 10t — Test console, roles and policies APIs (GU-85, GU-95, GU-96)

The auth flows are browser journeys that Swagger cannot follow, and the manual testing guide had grown to need SQL and copied tokens. Before the enterprise flows, build a small browser app to call every endpoint and run every workflow, and add the two missing admin APIs it needs. It is a test tool, not a product: plain forms and tables.

- **Sample web app** (`apps/ProjectTracker/ProjectTracker.Web`): React, Vite and TypeScript, with MUI, TanStack Query and TanStack Router. It may become the template other GroundUp apps copy. It has its own testing manual (`apps/ProjectTracker/ProjectTracker.Web/TESTING.md`); the API guide stays as the Swagger reference. The Vite dev server proxies `/api`, `/auth`, `/setup` and `/health` to the sample API, so cookies, SameSite and CSRF behave as in a real client. Development only; never packed. It calls only public HTTP endpoints; anything it cannot do through the API is a finding.
- **Post-sign-in redirect** (GU-87): the callback can redirect to an allowlisted return URL with a non-secret outcome, instead of leaving the browser on JSON. Needed by any browser client.
- **Roles API** (GU-95) and **policies and permissions API** (GU-96): tenant roles, policies, and the permissions they grant, with built-in role protection, an escalation guard and permission cache eviction. GU-95 also moved the default role for new members from the `auth.application.default-role` setting to `Tenant.DefaultRoleId`.
- **Console pages**, in order: scaffold and API client (GU-86), redirect (GU-87), setup wizard (GU-88), sign-in, session and tenants (GU-89), roles API (GU-95), policies and permissions API (GU-96), members, invitations and join links (GU-90), roles pages (GU-97), settings (GU-91), sample data (GU-92), diagnostics (GU-93), then the manual testing guide rewritten around the console (GU-94).
- From here on, a story that adds endpoints or flows also adds its console page (10e, GU-79, GU-80, Notifications).

Verification: every part of the manual testing guide runs from the console, except the steps deliberately done in the Keycloak admin console; a new role with a policy gives a member a permission without signing in again.

#### Phase 10t — Scoped access (GU-105)

Access moved from "tenant roles" to roles at **scopes**, so an application can grant access at any level it defines (a child organization, a workspace, a case) without new tables. Spec: `.kiro/specs/phase-10t-scoped-access`. Built in three parts: 105a (levels, hierarchies, chains, current scope), 105b (data model, permission check at a scope, granting, membership, scope lifecycle, flows), 105c (API, docs, then the web console).

- **Levels** registered in code and synced to `ScopeLevels`; System and Tenant from GroundUp (Tenant optional), the app's own below. Each level has an `IScopeHierarchy`; `IScopeChainService` walks a scope up to System.
- **Memberships, roles, policies and assignments** carry `(LevelId, ScopeId)`; one built-in Admin role per level (System Admin, Tenant Admin, ...). The System tenant row is gone.
- **The check** at a scope counts the scope and the ancestors whose levels inherit roles; System Admins pass everything. `scp` claim and `POST /auth/set-scope` select the current scope.
- **Granting** at a scope: visible and assignable roles, Active membership, Admins anywhere in the chain, `auth.roles.assign` at the scope or above with `auth.scopes.manage-below`; last-admin guard at System and top-level tenants only.
- **Membership** below the top level hangs under the parent membership; removal cascades. **Scope lifecycle** gives a new scope's creator its Admin role and cleans up a deleted scope.
- **API**: roles and policies at the current scope with owners; members added, removed and granted roles at a scope; System members; levels and children for pickers.
- Renames: `UserTenant` to `Membership`, SuperAdmin to System Admin, TenantAdmin to Tenant Admin, `settings.manage.tenant` to `settings.manage`, `[RequiresRole]` to `[RequiresSystemAdmin]`; the sample's `Project` to `Workspace`.

Verification: a parent tenant's Admin counts in a child tenant but not in a workspace until granted there; a workspace's creator is its Admin; removing a member ends their memberships below; the three setups (no Tenant level, tenants only, several levels) work; a check at a tenant is 3 queries cold and 1 warm whatever its depth.

#### Phase 10t2 — Scope per request (GU-112)
Each browser tab works in its own scope, in one organization or across organizations. The token becomes the identity with `tid` and `scp` as defaults; each request names its scope in `X-GroundUp-Scope`, checked on every request (entry rule, revocation and session length for that organization) by one resolution point. The web app carries the scope in a path prefix (`/s/{levelKey}:{scopeId}/...`). Enterprise organizations stay separate sign-ins. Spec: `.kiro/specs/phase-10t-scope-per-request`. Comes before GU-91 (settings pages).
Verification: one person, two tabs, two workspaces of one organization and of two organizations, each acting in its own; a scope the person cannot enter is 404; losing access applies on the next request. Scripted: `apps/ProjectTracker/ProjectTracker.Web/e2e/scope-per-tab.spec.ts` (TESTING.md Part 8) for the tabs, `RequestScopeApiTests` for the API (404s, removal on the next request, revocation and enterprise organizations, subdomains).
#### Phase 10t3 — Settings pages (GU-91)
Settings are authorized over the scope chain (`settings.manage` and `settings.read` at a scope, `settings.manage-below` and `settings.read-below` for the scopes under it; read-only above, System Admins included). The web app lists the settings with the value that applies in the tab's scope, and a setting's page shows it above (read-only, with links), here (editable) and below (one paged, searchable list per level, Only show overrides), with an editor per data type. Then the admin pages (definitions, groups, levels). Spec: `.kiro/specs/phase-10t-web-settings`.
Verification: a value at an organization applies to its workspaces until one overrides it; two tabs show each scope's value; `settings.read-below` shows the values below without Set; a value the caller may not read shows only set or not set; a System Admin defines a setting and an organization sees it, others cannot open Settings admin. Scripted: `apps/ProjectTracker/ProjectTracker.Web/e2e/settings.spec.ts` (TESTING.md Part 9).
#### Phase 10t4 — Field errors (GU-92, done in PRs #96 and #97)
`OperationResult` carries `FieldErrors` (field, message, code), filled by every GroundUp validation (`ToFailure`), with `FieldFailure` for business rules and `AsFailure` to pass a failure on; the web app shows each error under its field. The sample's demo data became tenant-scoped with validators. GU-92 then moved into Project Tracker (below).
#### Phase 10p — Project Tracker (GU-114)
The sample becomes **Project Tracker**, a small Jira-like work tracker (Organization › Project › Issue) that exercises every GroundUp module, for community organizations on a shared address and enterprise ones on their own subdomain with SSO. Design brief: `.kiro/specs/jira-light/brief.md`. Stories, in order: framework cleanup (GU-115: no application concepts in the framework, `RoleType.Custom`, a test host of its own, squashed migrations), implicit access per scope (GU-116: project access levels Private, Limited, Open), Jira-style addresses and the app shell (GU-117: organization slugs and project keys resolved to a scope, the Workspace level gets its key now; top bar, sidebar, gear and profile menus), one permission key per operation (GU-118) and related permissions (GU-110), projects (GU-113), issues (GU-92: the generic list with column filters, the side panel, For you). Later: Recent and Starred, a board, workflow, comments, attachments, notifications, filters, import, webhooks, an MCP server.

GU-115 (done): the app lives in `apps/ProjectTracker` (API, web app, unit and integration tests, its dev stack and realm). The framework's tests run on `tests/GroundUp.Tests.Host`, applications' tests use `GroundUpAuthWebApplicationFactory` (`GroundUp.Auth.Tests.Common`), and LayerRulesTests refuse any framework reference to `apps/`. The settings admin endpoints moved into `GroundUp.Api`. The application names its database, realm and clients (`GroundUp:Setup:Keycloak:AdminClientId`); Project Tracker's are `project_tracker`, `project-tracker`, `project-tracker-app` and `project-tracker-admin`. Each DbContext has one initial migration (`Initial`, `AuthInitial`), so existing dev environments reset once.
GU-116 (implicit access), GU-117 (addresses and the shell), GU-118 and GU-110 are done (spec `.kiro/specs/phase-10q-permission-keys/`): permission keys follow one convention, as AWS does (`module.resource.operation`; `read`, `create`, `update`, `delete` and the verbs `assign`, `delegate`, `revoke`; discrete and never implied), each permission is a `PermissionDefinition` with a detailed description, a translator note, an access level (Read, Write, Permissions management) and the keys it requires, and the policy editor groups and rolls up by access level and warns about missing related permissions. 22 old keys become 30 (keys nothing enforces are dropped; adding a member is `auth.members.create`, removing one `auth.members.delete`). Earlier phase entries keep the key names of their time; the full old-to-new table is in `.kiro/specs/phase-10q-permission-keys/requirements.md`. Four PRs (#115 to #118): the vocabulary and definitions; the switch (database, seeder, authorizer, API); the web app and guides; the editor. Dev environments reset once.

GU-113 (projects, spec `.kiro/specs/phase-10r-projects/`): Workspace becomes **Project** everywhere (level key `project`, `/api/projects`, built-in role "Project Admin"). A project has a name (unique per organization, ignoring case), a key (changeable: the old keys stay in `ProjectKeys`, keep working in addresses and cannot be taken), a description and an access level that maps onto the framework's implicit role: Private none, Limited Project Viewer, Open Project Member. `ProjectService` is the security boundary with its own keys (`projects.projects.read`, `create`, `update`, `delete`): create needs the key in the organization, the others at the project (or `auth.scopes.delegate` in the organization). GroundUp gained a small seam for roles an application defines in code: `IBuiltInRoleProvider` and `AddBuiltInRoles<T>()`, seeded by `BuiltInRoleSeeder` as System-owned roles and policies (read-only everywhere below), and `IBuiltInRoleResolver` to find one by name. Project Tracker supplies Project Viewer and Project Member through it. The web app has the Create project dialog, the first-project screen, a Projects page on `GET /api/projects` (what the person may open), the sidebar's five recent projects, and the project's Details page (details, key, access level, people, delete by typing the key). Three PRs; TESTING.md Part 13 and `e2e/projects.spec.ts`.

GU-92 (issues, done 2026-12-21; spec `.kiro/specs/phase-10s-issues/`): the sample's last story, in four sub-phases. **92A** the Issue (key `WEB-12` from a per-project number that is never reused; type, status, priority, assignee from the project's explicit members, reporter, estimate, story points, due date, flagged; audited, soft-deleted), its keys `projects.issues.read/create/update/delete` (Viewer reads, Member reads, creates and updates, Project Admin deletes) and its API; Customers, Orders and TodoItems are retired. **92B** the generic list, in the one shared `ListTable` so every table looks the same: a filter in each column header (contains, range, several values, on/off, a member), chips, a page size of 25, 50 or 100 with the API's cap of 100 shown when asked for more, and the whole view in the address as one readable parameter per field, turned into `FilterParams` in one place (filtering stays in the base repositories). The six Status dropdowns move into their columns; the issue list gains Due and Flagged and an Unassigned filter (a framework match on an empty value); the Members list filters Name and Email through `User.*` to show nested filtering (backlog review, 2026-12-21; refusing undeclared filter fields is GU-153). **92C** Jira's list with a detail section that slides out beside it (`?selectedIssue=WEB-12`), the full page at `/{org}/browse/WEB-12`, Create from the top bar. **92D** My issues and For you: the organization's For you page lists the issues assigned to me across its projects I may read (an organization-wide `GET /api/issues` that needs an assignee filter, checks `projects.issues.read` per project the assignee's issues are in, and filters in SQL), with a Project column sorted and filtered on the nested `Project.Name`; all statuses, newest update first; a row opens the issue's page (backlog review, 2026-12-21). Recent and Starred are GU-122, later. **Done:** 92A (PRs #124: the framework's `IScopePeopleService` and the retired sample data; #125: the Issue, its keys, roles and API) and 92C (the list with the section, the full page, the Create dialog, TESTING.md Part 14 and `e2e/issues.spec.ts`), and 92B (PRs #150 the framework: an empty filter value means no value, nested filters; #151 `ListTable`'s column filters, chips and page size, the issue list; and the other lists' PR; spec `.kiro/specs/phase-10s-issues-filters/`), and 92D (PR #153 the organization-wide `GET /api/issues`; and PR #154 the For you page: "Assigned to me" with the shared issue columns, TESTING.md 14.10; spec `.kiro/specs/phase-10s-my-issues/`). The sample exists to exercise GroundUp (multi-tenancy including enterprise organizations, events, telemetry, permissions, caching) with as little app code as possible, so each part is also a test of the framework; it is not a Jira clone.

GU-123 (logging and telemetry, done: PRs #128 and #129; spec `.kiro/specs/phase-10u-observability/`): structured logging and tracing before the enterprise flows. Code logs through `ILogger<T>`; Serilog is the provider, set up only in a new optional package `GroundUp.Observability` with OpenTelemetry traces (ASP.NET Core, HttpClient, Npgsql, GroundUp's events and background runs) and the built-in metrics, exported over OTLP. `ICorrelationContext` in Core; every log line carries the correlation ID, trace ID, tenant, user and scope of its own request (two tabs never mix). No emails, names or tokens in logs, and no query strings in request logs or spans (the sign-in callback's `code`, Keycloak's `?email=`). The sample sends everything to an Aspire Dashboard container in development and writes a JSON log file there that can be searched by correlation ID. TESTING.md Part 15 "Logs and traces" (Sample data and Diagnostics move to 16 and 17; GU-69 then took Part 16, and they are 17 and 18). No `ILoggingService`: `ILogger<T>` is the swappable layer.

**Order agreed with Rob (2026-12-17), up to closing authentication:** GU-92A (the Issue and its API) → GU-92C (the list on `ListTable`, the slide-out panel, the full page, Create) → GU-123 (logging and telemetry, before the riskiest flow) → GU-69 enterprise organizations, a realm per customer, in three parts (creating one with its realm and first admin; sign-in on its host, the join policy and enterprise invitations; TESTING.md, e2e and an enterprise organization using Project Tracker on its subdomain) → GU-74 and GU-75 (email verification at sign-up: whether the app checks `email_verified`, and a sign-up that finishes late) → GU-84 (auth flow diagrams, `docs/auth-flows.md`) → Phase 10 (GU-9) Done. Moved out of Phase 10 at its close (Rob, 2026-12-20): GU-64 to Notifications (GU-44); GU-79 and GU-80 to a new Phase 26, API Access (GU-152); GU-83 to the Settings module (GU-7); GU-107 to Phase 25 (GU-57), with GU-76. Then GU-92B (column filters), GU-92D (My issues), GU-125 outbox and GU-39 Audit (Phase 11, in progress since 2026-12-21; events demoable: an Events page and issue History), Notifications with Background jobs (GU-44, GU-45), GU-47 Caching. Foundation stories that each come with a small sample feature: GU-123 to GU-128, and reminders GU-129 to GU-138. Framework pieces are built as Project Tracker needs them, never all up front.
Verification: per story; for the phase, a person signs up, creates a project and issues, invites a teammate, and an enterprise organization does the same on its subdomain.

#### Phase 10e — Enterprise organizations: a realm per customer, first admin, sign-in on the organization's host (GU-69)

Riskiest sub-phase. Closes out all 7 flows.

An enterprise organization gets its own Keycloak realm: its users, passwords, sessions, signing keys, identity provider settings and login rules are its own, no customer knows anything of another, and offboarding deletes the realm. Standard organizations stay in the shared realm.

**Decisions (backlog review with Rob, 2026-12-18):**
- **A realm per enterprise customer.** Rejected: Keycloak Organizations (one realm, an organization per customer), which would share one user list, one set of signing keys and one admin console across customers. Accepted cost: a few hundred realms per Keycloak cluster; more customers means another cluster (a realm-to-cluster map, later).
- **Who creates one:** a setting, System Admins only (default) or any signed-in person with a verified email, with a cap per deployment.
- **Keycloak credentials:** a second admin client in the master realm that may only create realms, and administers those it creates. The shared realm's admin client is unchanged.
- **Identity:** one GroundUp user per realm account (realm + `sub`). Linking an enterprise account to the same person's shared-realm account: a later story.
- **First admin:** an invitation with TenantAdmin; registration in the realm is open until it is accepted, then closed; a second acceptance returns 409.
- **Who joins at first sign-in:** a policy per organization, Open (with `Tenant.DefaultRoleId`, GU-95) or Pre-registered only (a pending member matched by verified email). Group-based: GU-139.
- **The realm's app client:** redirect addresses of the organization's host; `private_key_jwt` (GU-143), so no per-realm secret.
- **Failure:** provisioning undoes its steps. Deactivating keeps the realm; deleting it is offboarding (GU-126).
- **Out of scope:** sign-in by email domain from the shared host (needs domain verification).
- **The intended flow:** a company signs up and picks its address (`acme.projecttracker.com`), which creates its realm and first admin. The admin connects the company's identity provider in that realm's Keycloak console (GroundUp builds no identity provider UI), and the company's IT assigns the app to a group in its own system. Staff open the address and sign in with their work account; Keycloak creates their realm account at the first sign-in and GroundUp the user and, under Open, the membership. Nobody registers.
- **Dev:** a `corp-idp` realm brokered into an enterprise realm as the company's OpenID Connect provider.

**Parts:**
1. Creating an enterprise organization (API, the System page, self-service when allowed): tenant, realm, app client, first-admin invitation, undo on failure; the master-realm credential in the setup wizard and the dev realm. **Built** (spec `.kiro/specs/phase-10v-enterprise-organizations/`; PRs #130 users in realms, the provisioning credential and the provisioner; #131 settings, the service with undo, the sweep and realm sync, the API; and the pages PR): `User.RealmName` (one GroundUp user per realm account), realm `org-{tenantId:N}`, the realm's password length and session times from settings and kept in step, the System › Organizations dialog and First admin panel, TESTING.md Part 16 and `e2e/enterprise.spec.ts` (which deletes its realm and soft-deletes its organization until offboarding, GU-126, exists). Next: GU-143, then part 2's spec (the enterprise host needs its own host-only cookie).
2. Sign-in on the organization's host (spec `.kiro/specs/phase-10x-enterprise-sign-in/`). **Built** in four PRs (#139 identity per realm and the host's cookies; #140 the first admin, registration closing and console rights; #141 the join policy, Organization › Sign-in and the company sign-in hint; the invitations PR), recorded in ARCHITECTURE.md, Enterprise Organizations. An expired invitation's role is not kept when its invitee joins an Open organization (Rob, 2026-12-20). As planned: (a) identity per realm: the (`RealmName`, `ExternalUserId`) index, email lookups by realm, sign-out to the organization's realm, and a host-only sign-in cookie of its own name on the enterprise host (each host reads only its own); (b) the join policy, a `Tenant.JoinPolicy` column, Open by default with the default role (Member) set at creation, or Pre-registered only (a pending invitation for the verified email, accepted at sign-in); the first-admin guard (membership saved, then registration closed, the realm sync retrying; 409 from GroundUp's data); the tenant admin's console rights (`manage-identity-providers` and the view roles only, in their realm); the realm's first broker login linking the first admin's password account and provider account; a break-glass way to the password sign-in; (c) enterprise invitations with links on the organization's host and several emails at once (sent by email once Notifications exists). Join links stay refused for enterprise organizations. GroundUp creates no realm accounts: they come from the company's provider. Token refresh never calls Keycloak; Keycloak tokens sent directly as bearer tokens stay shared-realm only.
3. Walkthrough (spec `.kiro/specs/phase-10y-enterprise-walkthrough/`): the journey a customer takes with no staff involved. **Built** in four PRs (#143 Copy link and self-service, the API; #144 the pages; #145 `corp-idp` and the company e2e; the walkthrough PR), with TESTING.md Part 16 run end to end by Kiro and by Claude, which found and fixed: the first admin's invitation opening sign-in instead of registration, the gear missing Sign-in for an enterprise organization, project roles offered as the default role, and a few labels. As planned: **Copy link** (whoever creates or resends an invitation sees its link once, for every organization, until email exists; the first admin's link shown to the creator); `corp-idp`, a dev-only Keycloak realm that plays the company's sign-in system; Project Tracker turns on self-service creation (`auth.enterprise.creation` = `verified-users`; GroundUp's default stays System Admins only); e2e of a company on `corp-idp` (connected through Keycloak's admin API); TESTING.md Part 16 for parts 1 to 3, written so an agent can run it (the first admin connects `corp-idp` in the realm's console by hand); and `docs/enterprise-admin-guide.md` (connecting a provider, Trust email, guests, leavers, the password sign-in).

People outside the company are added as guests in the company's own identity provider (Entra B2B, Okta external users): nothing to build. Not planned: password accounts in the realm by invitation, or signing in with a shared-realm account. Leavers lose sign-in when the company removes them; the membership is removed by hand until SCIM (GU-141).

GU-143 (built before part 2 in four PRs: #135 the keys table, provider, signer and rotator; #136 signed Keycloak calls, the publisher and setup; #137 PAR; PR 4 administration, the health check, System › Sign-in keys and TESTING.md Part 17; spec `.kiro/specs/phase-10w-signed-client-authentication/`): every Keycloak client authenticates with `private_key_jwt` and GroundUp keeps and sends no secret: the app clients (shared and every enterprise realm), the admin client and the provisioning client. The API's public keys are written into each client (`jwks.string`), so Keycloak never calls the API; keys live in one `AuthClientKeys` table behind an `IClientKeyProvider` interface: this story ships the database provider (private key encrypted with the AES-GCM master key, generated by GroundUp or imported by the deployment); AWS KMS (GU-147), Azure Key Vault (GU-148) and HashiCorp Vault (GU-149) are later packages, and changing provider is a rotation. ES256 by default, PS256 supported, the algorithm a setting applied through a rotation (crypto agility: ML-DSA, FIPS 204, is a new signer once Keycloak verifies it). Rotation every 90 days and on demand. PAR required on every app client. After setup, a System Admin repairs the clients with a Keycloak master admin's sign-in (`POST /api/system/client-keys/repair`): the way back when the keys and Keycloak are out of step, and how the provisioning client gets a new key. The health check `client-keys` reads the table only (Unhealthy with no Active key; Degraded for a stuck rotation, clients behind, or a key a person must replace near its date). Recorded in ARCHITECTURE.md, Signed Client Authentication.

**Related stories:** GU-139 groups, GU-140 people without email, GU-141 SCIM, GU-142 MFA, GU-143 `private_key_jwt` and PAR (before or with part 2), GU-144 FIPS, GU-145 post-quantum readiness, GU-146 .NET 10, GU-147 to GU-149 key providers, GU-150 customer-managed keys (an organization encrypts its data with its own key). The target is a deployment that can pass FedRAMP with FIPS-validated cryptography, for customers that sign in with email and those that do not.

Verification: creating an enterprise organization creates a working realm and client, and a failure leaves nothing behind; the first-admin invitation works once (then 409, registration closed); sign-in on the organization's host uses its realm only, with no picker; Open joins a first sign-in with the default role and never twice; Pre-registered only refuses others; an enterprise account never reaches a standard organization's data and a shared-realm token never reaches an enterprise organization.

#### Phase 10 close-out: email verification and the flow diagrams (GU-74, GU-75, GU-84)

- **GU-74 and GU-75 (done, PR #147; spec `.kiro/specs/phase-10z-email-verification/`):** no app-wide refusal of unverified emails; Keycloak's Verify email decides, and GroundUp reads `email_verified` in four places (ARCHITECTURE.md, Email Verification). The sign-in window `FlowStateExpirationMinutes` is 30 minutes (was 10), Keycloak's default Login timeout; a verification link opened in another browser is documented, not built around.
- **GU-84 (done, PR #148 and its part 2; spec `.kiro/specs/phase-10z-auth-flow-diagrams/`):** `docs/auth-flows.md`, 21 flows and the sign-in callback, each with what is written, the errors and the tests that prove it; `AuthFlowsDocTests` fails when a named test, e2e title, TESTING.md part or linked heading no longer exists. The unused `FlowType` values 3, 4 and 6 were removed. One gap, left without a story: `POST /setup/complete` succeeding over HTTP has no test of its own (`BootstrapConcurrencyTests` covers the service, and every e2e run starts from `dev-setup.ps1`, which calls it). Native and Bearer clients and API keys get their diagrams with GU-79 and GU-80 (Phase 26, GU-152).
- **After the close (Rob, 2026-12-21):** the enterprise add-ons and compliance stories (GU-139 to GU-142, GU-144, GU-145, GU-147 to GU-150) are grouped under Phase 27, Enterprise and compliance (GU-154); GU-127 (service API keys) was closed as a duplicate of GU-80. The enterprise work the current flows need is done; real email (GU-64) and offboarding (GU-126) come with Notifications and Background jobs.

### Manual Verification (full suite, validated in 10e)
1. Standard tenant creation + first user signup via Keycloak (10c)
2. Invitation flow — invite a user, accept via Keycloak (10d)
3. Join link flow — share a link, accept via Keycloak (10d)
4. Enterprise tenant provisioning — create realm, first admin registers (10e)
5. Enterprise invitation — invite into enterprise realm (10d + 10e)
6. SSO auto-join — first-time login against enterprise realm auto-creates membership with tenant's default role (10e)
7. Multi-tenant selection — user with multiple memberships switches tenants on the general app (10c)
8. Token refresh — sliding expiration at halfway point (10c)
9. Standard tenant subdomain — login pinned to tenant, no picker even when user has multiple memberships (10c)
10. Cross-subdomain authentication — login on `acme.sampleapp.com` and access at `sampleapp.com` (parent-domain cookie travels naturally between subdomains of the configured app domain). (10c)

### Success Criteria
- [ ] Keycloak starts via Docker against pinned version with realm imported
- [ ] All 7 auth flows work end-to-end
- [ ] Login behavior matches the host-based table above (general app, standard subdomain, enterprise subdomain)
- [ ] `IHostTenantResolver` correctly resolves subdomain → `Tenant.Slug`; unknown host → no tenant
- [ ] `AuthFlowState` rows are one-shot (consumed rows reject replay with 410)
- [ ] Invitation emails go through `IInvitationEmailSender` stub (logging-only); GU-64 tracks the swap to Notifications
- [ ] Tokens issued correctly with tenant/user claims
- [ ] Cookie-based and header-based auth both work
- [ ] Cross-subdomain cookie sharing works (parent-domain cookie travels between subdomains of the configured app domain)
- [ ] `auth.roles.assign-system` enforced through `IUserRoleService` for every role-assignment path

### Commit
Each sub-phase ships its own PR. The umbrella commit message after all five merge:
```powershell
git commit -m "Phase 10: Keycloak integration and auth flows (10a–10e)"
```

---

## Phase 11: Audit Module

### Goal
Events that are never lost, and an audit trail built on them. Events must be demoable in the GroundUp presentation: that they are fired and that something responds (backlog review with Rob, 2026-12-21). Not on the day each story closes; once both are done.

### What to Build
**GU-125, the transactional outbox (first; done 2026-12-22, PRs #156, #157 and #158; spec `.kiro/specs/phase-11a-outbox/`):**
- Events written in the same transaction as the change (an outbox table), delivered by a background worker, retried, marked done; listeners idempotent by event id. The in-process bus first; the distributed bus (Phase 23) reuses it.
- `EntityUpdatedEvent` carries the changed fields (name, old value, new value).
- Project Tracker: an **Events** page (type, record, who, when, status Waiting/Delivered/Failed, attempts, each listener's result). Organization admins see their organization's events, a system admin all of them; the full content is shown to admins (sample data).
- Dev tools switches, Development only: pause delivery; make a listener fail the next N times.

**GU-39, the audit module (second; backlog review with Rob, 2026-12-22; done 2026-12-22, PRs #159, #160 and #161; spec `.kiro/specs/phase-11b-audit/`):** opt-in at setup (`AddGroundUpAudit(audit => audit.Record<IssueDto>())`, no attribute, so DTOs stay clean and an app can audit framework records and events); Project Tracker audits issues and projects for now; who is the user's id and their name at the change, captured when the event is published; Project Tracker writes one manual entry (a project key change); History for anyone who may read the issue, the Audit log page with a new `audit.read`; kept forever by default with an optional retention; projects `GroundUp.Audit`, `.Core`, `.Data.Postgres` with their own context (the app's database by default), table `AuditEntries`; 39A the framework, 39B the sample.
- AuditLog entity and DTOs; listeners for EntityCreated/Updated/Deleted, delivered through the outbox; `IAuditService.LogAsync` for manual entries; an opt-in per entity; the audit data layer (same database, or its own connection string); query endpoints (entity, user, tenant, date range, correlation ID).
- Project Tracker: **History** on each issue ("Erin changed Priority from High to Lowest"), and an **Audit log** page for organization admins on `ListTable` with column filters, manual entries included.

**Later, its own story:** GU-155, live refresh of open pages when issues change (Project Tracker epic GU-114).

### Manual Verification (the demo, once both are done)
1. Change an issue. **Events** shows its event Delivered, with the Audit listener's result; the issue's **History** shows the change with old and new values.
2. Dev tools: pause delivery. Change the issue again: it is saved, its event is Waiting and History has no new line. Resume: the event is Delivered once and the line appears.
3. Dev tools: make the Audit listener fail twice. Change the issue: Events shows two failed attempts, then Delivered; History has one line, not three.
4. A manual entry (a project key change) appears in the **Audit log**, filterable by who, record, date and correlation ID.

### Success Criteria
- [x] No event lost when the process stops between the save and the delivery; none delivered twice to a listener (GU-125)
- [x] Automatic audit logging for audited entities, with old and new values (GU-39)
- [x] Manual audit entries via IAuditService (GU-39)
- [x] Audit logs include: who, what, when, old values, new values, correlation ID (GU-39)
- [x] Audit log queries work (GU-39)
- [x] Audit failures don't block business operations: the entry is written by an outbox listener after the change is saved, and retried (GU-39)
- [x] The demo above runs in TESTING.md (Parts 18 and 19) and e2e (`events.spec.ts`, `audit.spec.ts`)
### Commit
```powershell
git add -A
git commit -m "Phase 11: Audit module with event-driven and manual logging"
git push
```

---

## Phase 12: Object-Level Security Module

### Goal
Role-based access control on the data, not only on the features (GU-40). Today a permission held in a scope covers every record in it; this adds a check on the record. It must perform at Discover's size (tens of millions of documents in a case), and work unchanged with a database per case (GU-101).

**GU-40 (done 2026-12-23, PRs #163 to #167; spec `.kiro/specs/phase-12-object-security/`; guide `docs/object-level-security.md`):** the performance test first (10 million records, results P1 to P8 in the design), then the module (`GroundUp.Security`, `.Core`, `.Repositories`, `.Data.Postgres`, `.Api`), the hidden entries of the Audit log and the Events page, and Project Tracker's areas (API and Project settings › Areas). Follow-ups: the capped count (GU-156), audited role assignments (GU-157, step 4's Audit log line), a deleted scope's grants (GU-158).

### Decisions (backlog review with Rob, 2026-12-22)
- **Narrow only:** a grant can remove access the scope gives, never add it. Widening only if a real app needs it.
- **The existing roles and policies, no groups.** A grant is a role, a container and a policy ("Reviewer has *Document reviewer* on level A"); the policy's Allow/Deny per permission covers CRUD and an app's own actions.
- **GroundUp provides the mechanism, the app what is protected:** GroundUp the grants, effective grants, query filter, action check, services, events and audit; the app its secured entities and the entities that act as containers. No framework container entity.
- **One access key per secured record:** its container's id, its own id (single-record grants), or empty.
- **Nested containers:** a grant covers the containers inside; one lower down can be restricted further. Deny wins across roles and down the tree.
- **Effective grants stored** per container (own plus inherited), recomputed when a grant changes or a container moves; they hold policy ids, so a policy edit needs no recompute.
- **The check:** the feature permission in the scope, and an Allow on the record's container from one of the person's policies with no Deny; roles and policies worked out once per request and passed as ids.
- **Modes per secured type:** Off, Implied (visible unless denied), Explicit (needs an Allow); set at setup, changeable per scope through settings. Records without a container are visible (an Explicit option hides them).
- **Admins** see a restricted container only through a grant (audited). **A record you may not read is not found.**
- **Grants beside the records,** in the same database context, as the outbox tables are. With a database per case, the case database holds its records, containers, grants, roles, policies and outbox (not built now).
- **A performance test first** (millions of records, both modes, deep trees, containers against single-record grants).

### What to Build
- The grants, effective grants and their recompute; the secured repository's filter; the action check; grant, revoke and list services with permissions, events and audit; the modes.
- Settings below the Tenant level (Group, Case, User) can later be authorized by grants: GU-77 left `ISettingsAuthorizer` (in `GroundUp.Core`) as the extension point; GU-91 authorizes every level over the scope chain (`settings.manage`, `settings.manage-below`).
- Project Tracker: **Areas**, a tree in each project; an issue sits in one area or none; Project settings › Areas with each area's grants and the mode.

### Manual Verification (the sample)
WEB has areas Frontend, Backend › Payments, Security › Vulnerabilities and Pen tests, in Explicit mode.
1. Developer has *Issue worker* on Frontend and Backend: Dana sees those issues and Payments', not Security's; opening a pen test by its link is not found.
2. Sam (Developer and Security team; Security team has *Issue worker* on Security, *No update* on Pen tests) sees everything and cannot update a pen test.
3. Carl (Contractor, *Read only* on Frontend) sees Frontend read-only.
4. Ann (Tenant Admin) sees Security only after adding herself to Security team; the Audit log shows it.
5. Moving an issue to Security hides it from Dana on her next page; granting Contractor on Backend shows Carl Backend and Payments.

### Success Criteria
- [x] Allow, inheritance and deny work in lists, counts and single fetches
- [x] Actions need the feature permission and the container's Allow, with no Deny
- [x] Off, Implied and Explicit modes, per secured type and per scope
- [x] Grants, revocations and policy edits take effect without rewriting records
- [x] Single-record grants work through the same access key
- [x] Integration tests prove the boundaries; the performance test results are recorded
- [x] The sample above runs in TESTING.md (Part 20) and e2e (`object-security.spec.ts`); the full story of Dana, Sam, Carl and Ann in `ObjectSecurityApiTests`

### Commit
```powershell
git add -A
git commit -m "Phase 12: Object-level security module"
git push
```

---

## Phase 13: NuGet Packaging & Distribution

### Goal
Set up the NuGet packaging pipeline and prove a separate consuming application can reference GroundUp packages.

### What to Build

**13.1 — NuGet packaging**
- Configure .csproj files with PackageId, Version, Description, etc.
- `dotnet pack -c Release -o ./nupkgs`
- Verify .nupkg files are created for each module

**13.2 — Local NuGet feed**
- Create local NuGet source folder
- `dotnet nuget add source C:\repos\groundup\nupkgs --name GroundUpLocal`

**13.3 — MyStore consuming application**
- New repo: `mystore`
- New solution with MyStore.Api web project
- Reference GroundUp packages via PackageReference
- Create Store entity, StoreDto, StoreRepository, StoreService, StoreController
- Wire up with AddGroundUpApi(), AddGroundUpApiPostgres()
- Verify CRUD works via Swagger

**13.4 — GitHub Packages (optional)**
- GitHub Actions to pack and publish on release tags

### Success Criteria
- [ ] `dotnet pack` produces .nupkg for each module
- [ ] MyStore references GroundUp packages (not project references)
- [ ] MyStore CRUD works end-to-end using only GroundUp base classes
- [ ] MyStore developers only write entity, DTO, mapper, and optional custom service

### Commit
```powershell
git add -A
git commit -m "Phase 13: NuGet packaging and MyStore consuming app"
git push
```

---

## Phase 14: CI/CD Pipeline

### Goal
Set up automated build, test, pack, and publish via GitHub Actions.

### What to Build
- GitHub Actions workflow: build + test on every PR
- Path-based triggers (only run affected module tests)
- Separate workflow: pack + publish NuGet packages on release tags
- Branch protection rules on main

### Success Criteria
- [ ] PRs trigger automated build and test
- [ ] Only affected module tests run on each PR
- [ ] Release tags trigger NuGet package publishing
- [ ] Main branch protected (requires passing CI)

---

## UI modernization (GU-163)
### Goal
Give Project Tracker a modern look and Jira's organization of things, and make that design the standard for every UI built on GroundUp. Spec: `.kiro/specs/ui-modernization/` (the decisions, the target navigation and the mockups); the rules: `.kiro/steering/ui-design.md`.
### Decided (Rob, 2026-12-23 and 24)
- Option A, Clean, in light and dark with a Light / Dark / System switch; Jira's organization when in doubt; MUI with a new theme; Inter; Lucide icons; 14px body text.
- The settings gear has three entries (Personal settings, Organization settings, System administration), each opening a settings area with its own grouped menu.
- Signed out, people go straight to the identity provider's sign-in (Keycloak, in our theme); organizations are created after sign-up.
### Stories
| Story | What | State |
|---|---|---|
| GU-164 | Foundation: the theme (light and dark, no flash on load), Inter, Lucide, the design rules | Done (#171, #172) |
| GU-165 | App shell: top bar, sidebar, the gear and the account menu, the project header and tabs, the developer panel | Done (#173, #174) |
| GU-166 | Settings areas: Organization, Project, System administration, Personal (with GU-162); the gear has three entries. Renaming an organization (a General page) is GU-170, the demo scripts GU-171 | In review (2 PRs) |
| GU-167 | Signed out and first run: Keycloak's sign-in in our theme, a small `/sign-in`, Create your organization, Profile and sessions | |
| GU-168 | Pages: lists, the issue page, For you, Recent, Starred, dialogs and forms | |
| GU-169 | Quick search: issues, projects and pages from the top bar (`/` and Ctrl K) | Done in three PRs: issues across projects without an assignee (API), the search panel with `/` and Ctrl K, issues and the Search results page |
| GU-122 | Recent and Starred: the sidebar's pages and the star buttons | Done in three PRs: project stars on the server (table, API), star buttons and the Starred page, Recent (projects and issues in the browser) and the Recent page |

Order: GU-164, GU-165, GU-166, GU-169, GU-122, GU-167, GU-168.
### Success Criteria
- [ ] Every page in the new design, in light and dark, with WCAG AA contrast
- [ ] Navigation as in `.kiro/specs/ui-modernization/README.md`; addresses unchanged
- [ ] All suites and e2e green after each story
---
## Future Phases (Planned — Build When Needed)

### Phase 15: Caching Module
Build ICache abstraction with in-memory default. Migrate permission service from direct IMemoryCache to ICache. Future: GroundUp.Caching.Redis for distributed caching. Multi-tenant cache key scoping. **Also required (GU-71):** replace `InMemoryTokenRevocationStore` with an `ICache`-backed `ITokenRevocationStore` (interface in `GroundUp.Auth.Core.Abstractions`, spec `phase-10c-token-revocation`) so revocations are visible across all application instances, and registered before `AddGroundUpAuth` (it uses `TryAdd`). Entries must live 121 minutes (maximum token lifetime plus 1). Until then revocation is immediate only on the instance that handled the leave, and bounded elsewhere by the token lifetime (`auth.session.token-lifetime-minutes`, default 15, maximum 120). Production refuses to start with the in-memory store unless `GroundUp:Auth:AllowInMemoryTokenRevocationStore` is set; a shared store removes the need for that option.

### Phase 16: File Storage Module
Build IFileStorageService abstraction with local disk implementation. Future: GroundUp.FileStorage.S3 for AWS, GroundUp.FileStorage.AzureBlob. File metadata tracking, multi-tenant file scoping, integration with Security module for file-level access control.

### Phase 17: Feature Flags Module
Build on top of Settings module. On/off flags, percentage-based rollout, user/tenant targeting, date-based activation. Multi-tenant aware. Performance-sensitive with caching. Feature flag lifecycle management (flags are temporary, unlike settings).

### Phase 18: Webhooks Module
Outbound webhook delivery. Webhook subscription management with event filters. Subscribes to IEventBus events. HTTP delivery with HMAC-SHA256 payload signing. Retry queue with exponential backoff. Dead letter queue. Multi-tenant subscriptions.

### Phase 19: Import Module
Bulk import framework. Parse CSV/Excel/JSON files. Column mapping with auto-detection. Row-level validation with error reporting. Batch processing for large files. Dry-run mode. Async processing via Background Jobs. Progress tracking.

### Phase 20: Workflow Module
State machine engine. State definitions, transitions, guards (conditions), actions (side effects). Workflow templates in database, configurable per tenant. Audit trail of state transitions. Integration with Notifications and Events.

### Phase 21: UI Metadata Module
Data-driven UI metadata system. DTO property metadata: display labels, input types, field order, grouping, validation messages, visibility rules. Metadata endpoint per resource. Layered metadata sources (auto-derived → config-based → attribute-based). Separate from Core — opt-in module.

### Phase 22: Localization
Add resource files (.resx) for all framework-provided strings. Replace hardcoded English strings with resource references. Locale resolution from headers/user preference/tenant config. This is a cross-cutting refactor, not a new module.

### Phase 23: Distributed Events
GroundUp.Events.RabbitMQ, GroundUp.Events.Aws.Sns, GroundUp.Events.Kafka — same IEventBus interface, distributed implementations. Consuming app swaps registration, zero code changes.

### Phase 24: Background Jobs — Hangfire
GroundUp.BackgroundJobs.Hangfire — production-grade implementation with dashboard, persistence, retries. Drop-in replacement for in-process implementation.

### Phase 25: Terraform / AWS Infrastructure
ECS/EKS deployment configurations. RDS PostgreSQL. Secrets Manager. CloudWatch. ECR. Reusable Terraform modules for consuming apps.

**Also in this phase (GU-76):** automate the Keycloak configuration (realm login settings, SMTP, SSO session limits, client redirect URIs, the admin client) as infrastructure as code instead of manual console steps. Direction so far: Keycloak is the source of truth for what it enforces, so prefer IaC (Terraform Keycloak provider, `keycloak-config-cli`, or a fuller `realm.json`) over new GroundUp settings that push values into Keycloak. GroundUp keeps only the settings it needs to read. Open questions are in the Jira task (per-host redirect URIs, per-tenant realms for enterprise, secrets, local development).

---

## General Rules for All Phases

**Commit frequently.** After every sub-step that compiles and works, commit. Small commits with clear messages.

**Don't skip verification.** Every phase has manual verification steps. Do them. If something doesn't work, fix it before moving on.

**Use Claude Code for building, this chat for architecture.** If you hit a design question during a phase, come back to this conversation to discuss it. Use Claude Code for the actual code generation.

**Run tests continuously.** After Phase 4, run `dotnet test` after every change. Tests should never be broken.

**Keep the Sample app current.** As you build new modules, wire them into the Sample app so you always have a working end-to-end demo.

**Use resource strings from day one.** Even in early phases, use `_localizer["ItemNotFound"]` patterns instead of hardcoded English strings, so localization can be added later without rewriting.
