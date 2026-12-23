# GroundUp Framework — Project Rules

This is a modular, enterprise-grade foundational framework for .NET 10+ distributed as NuGet packages. It is NOT an application — it is building blocks that applications consume. Full architecture details are in #[[file:CLAUDE.md]].

## Architecture Principles

- Framework, not application. Never assume GroundUp is the final product.
- SDK-first: all authorization and business logic lives in the service layer, never in controllers. Controllers are thin HTTP adapters.
- Strict layered architecture: API → Services → Repositories → Data. Never skip layers.
- Multi-tenancy is foundational. Tenant isolation is enforced at the repository level automatically.
- Every module is independently optional. The core API module works completely without authentication or any other module.

## Project Naming Convention

Only the framework's API layer project uses `.Api` in its name (`GroundUp.Api`). All other framework projects use `GroundUp.*` without `.Api`, because they work equally well in SDK-only scenarios where no API layer is present. Applications built on GroundUp (`apps/`) have their own names, such as `ProjectTracker.*`; the framework knows no application concept. No project under `src/` or `tests/` references one under `apps/` (LayerRulesTests checks it). Project Tracker's dev stack (compose files, `keycloak/realm.json`) is in `apps/ProjectTracker/`; `scripts/` resets and sets it up.

| Project | Purpose |
|---|---|
| GroundUp.Core | Foundational types: entities, DTOs, interfaces, enums, OperationResult |
| GroundUp.Events | Event abstractions and in-process event bus |
| GroundUp.Data.Abstractions | Repository and data access interfaces |
| GroundUp.Repositories | Base repository implementations |
| GroundUp.Data.Postgres | Postgres-specific EF Core setup |
| GroundUp.Services | Base service layer with validation and event publishing |
| GroundUp.Api | Base controllers, middleware, API infrastructure (the framework's only .Api project) |
| ProjectTracker.Api | Project Tracker's API, an application built on GroundUp (`apps/ProjectTracker`) |
| ProjectTracker.Web | Project Tracker's web app |
| ProjectTracker.Tests.Unit | Project Tracker's unit tests |
| ProjectTracker.Tests.Integration | Project Tracker's integration tests |
| GroundUp.Tests.Common | Test helpers for any app: GroundUpWebApplicationFactory, IntegrationTestBase, TestAuthHandler (`src/`) |
| GroundUp.Auth.Tests.Common | Auth test helpers for any app: GroundUpAuthWebApplicationFactory, TestIdTokenValidator (`src/`) |
| GroundUp.Tests.Unit | Unit tests (xUnit + NSubstitute) |
| GroundUp.Tests.Integration | Integration tests (xUnit + Testcontainers), run on GroundUp.Tests.Host |
| GroundUp.Tests.Host | The framework's own test host: HostDbContext, TestItem, Team; never packed |

## Project Dependency Rules

```
GroundUp.Api → Services → Repositories → Data.Abstractions ← Data.Postgres
All layers → Core (DTOs, entities, interfaces, enums)
Events → Core only
```

- GroundUp.Api ONLY depends on Services and Core
- Services depend on Data.Abstractions (interfaces) and Core
- Services MAY depend on other modules' service INTERFACES for cross-module orchestration
- Repositories depend on Data.Abstractions and Core
- Data.Postgres depends on Repositories, Data.Abstractions, and Core
- These rules are enforced by `tests/GroundUp.Tests.Unit/Architecture/LayerRulesTests.cs` on the compiled assemblies. Fix a violation instead of allowlisting it; the allowlist is empty (since GU-82) and may only hold a known exception with a Jira story that removes it
- Core has ZERO dependencies on other GroundUp projects
- Cross-module communication goes through service interfaces — never access another module's repositories directly

## Layer Rules

### Controllers (GroundUp.Api)
- ZERO business logic, ZERO security checks
- Convert OperationResult<T> to ActionResult
- NO [Authorize] attribute — security is enforced at the service layer
- No direct repository access — services only
- Route pattern: [Route("api/[controller]")]

### Services (GroundUp.Services)
- This is the business logic AND security boundary
- All public methods return OperationResult<T>
- Validation via FluentValidation before calling repositories
- Publish domain events via IEventBus after successful operations
- [RequiresPermission] attributes go on service INTERFACE methods
- Never access HttpContext directly — use ICurrentUser and ITenantContext
- Must work identically whether called from a controller (API) or directly (SDK)

### Repositories (GroundUp.Repositories)
- All public methods return OperationResult<T> — never throw for business logic
- Use queryShaper hooks for customization in derived repositories
- Always use AsNoTracking() for read-only queries
- Tenant filtering is automatic in BaseTenantRepository
- Mapperly mappers for entity ↔ DTO conversion

### Data (GroundUp.Data.Postgres)
- Entity configurations use Fluent API (IEntityTypeConfiguration<T>), never data annotations for schema
- SaveChanges interceptor handles IAuditable fields and ISoftDeletable interception
- Global query filters for ISoftDeletable entities
- UUID v7 default value generation
- Provider-specific error detection (Postgres error codes) lives here only

## Coding Conventions

- Target net10.0, nullable reference types enabled everywhere
- Async all the way down — no .Result, .Wait(), or Task.Run() wrapping async code
- Use sealed on classes not designed for inheritance
- Use records for DTOs, value objects, and events
- File-scoped namespaces
- One class/interface per file
- All user-facing strings use resource strings for localization

### Naming
- Interfaces: I prefix (IUserRepository)
- DTOs: Dto suffix (RoleDto)
- Entities: no suffix (Role)
- Services: Service suffix (RoleService)
- Repositories: Repository suffix (RoleRepository)
- Events: past tense (EntityCreated, OrderPlaced)
- Extension classes: {Module}ServiceCollectionExtensions
- Seeders: Seeder suffix (DefaultRoleSeeder)

### Permission keys (GU-118)
- Shape `{module}.{resource}.{operation}`, or `{module}.{operation}` for a single-resource module; operations `read`, `create`, `update`, `delete`; extra verbs only those in `PermissionConvention.ExtraVerbs` (`assign`, `delegate`, `revoke`), each with its reason
- Discrete and never implied, as AWS: no `manage` or `write` keys, and `update` never allows `read`
- One access level per key (Read, Write, Permissions management), used by the policy editor, never by the check
- Declare each permission as a `PermissionDefinition` in an `IPermissionDefinitionProvider`: Name (40 characters at most), Description (what it allows, where it shows in the app, what it does not include, what it is used with; 60 characters at least), TranslatorNote, access level, `Requires`
- Add a key only when something enforces it

### Error Handling
- Business logic errors: return OperationResult.Fail(...) — NEVER throw exceptions
- Cross-cutting errors: use typed exception hierarchy (ForbiddenAccessException, NotFoundException, ConflictException, ValidationException, BusinessRuleException)
- All error responses include the correlation ID

### Mapping & Validation
- Mapperly (source generator) — NOT AutoMapper
- FluentValidation for all input validation, validators in .Core projects
- Validation runs in the service layer before repository calls

### Database
- EF Core with Fluent API — NOT data annotations for schema
- All entity configurations in separate EntityConfiguration classes
- Migrations managed per data project
- Database-agnostic in repositories — provider-specific code ONLY in Data.Postgres
- Connection string comes from the consuming application

### Testing
- xUnit + NSubstitute (NOT Moq)
- Test naming: MethodName_Scenario_ExpectedResult
- Testcontainers for real Postgres (NOT EF InMemory)
- WebApplicationFactory-based integration tests
- All suites must pass with no known failures or skips; they will be a CI merge gate (GitHub Actions, Linux). Tests must run on a clean runner with only Docker and the .NET SDK: pinned container images, no dependence on test order or on data left by other tests, no fixed host ports, no machine-specific paths, and no sleeps to wait for background work (a short fixed wait is acceptable only to cross a clock boundary, such as a token's issued-at second)

### Logging
- Structured logging through `ILogger<T>`, Serilog as the provider (swappable in `GroundUp.Observability`), with the correlation ID in every entry
- Never log sensitive data (passwords, tokens, PII)

## Anti-Patterns (NEVER DO)

- Never use int for entity IDs — always UUID v7 (Guid)
- Never use AutoMapper — use Mapperly
- Never throw exceptions for business logic — return OperationResult.Fail
- Never access repositories from controllers or middleware — go through services (enforced by LayerRulesTests; do not add allowlist entries without a story to remove them)
- Never put security logic in controllers — service layer is the boundary
- Never hardcode connection strings or secrets in framework code
- Never use Task.Run(() => asyncMethod()).Result — async all the way
- Never put provider-specific code in repositories or services
- Never use string matching on exception messages — use typed exceptions
- Never use Castle.DynamicProxy
- Never create ApiResponse<T> — OperationResult<T> is the ONE result type
- Never use DateTime.Now — always DateTime.UtcNow
- Never use data annotations for database schema
- Never let a module register another module's services
- Never use EF InMemory for integration tests
- Never force soft delete or audit fields on all entities — opt-in via interfaces
- Never assume authentication is present
- Never send notifications synchronously — use background jobs

## Key Patterns to Preserve

1. QueryShaper hooks: `Func<IQueryable<T>, IQueryable<T>>?` in base repositories
2. FilterParams: exact match, contains, min/max range, multi-value, search term, sorting, paging
3. Tenant hierarchy with ParentTenantId
4. User → UserTenant many-to-many with per-tenant ExternalUserId
5. Permission interceptor at service layer (not Castle.DynamicProxy)
6. Dual JWT authentication (identity provider + custom app tokens)
7. Auth flow state machine with callback-based state parameter encoding
8. Permission caching with per-user keys and invalidation
9. ExpressionHelper for dynamic LINQ expression building
10. OperationResult with static factory methods
11. ServiceCollectionExtensions pattern: AddGroundUp{Module}()

## Code Review Before Commit

Before committing any production code or test code, perform a self-review:
- Check for potential bugs, edge cases, or null reference issues
- Verify error handling is consistent (OperationResult for business logic, let unexpected exceptions propagate)
- Confirm naming conventions are followed (file-scoped namespaces, XML docs, sealed/abstract where appropriate)
- Look for missing test coverage or scenarios not accounted for
- Identify any improvements to the implementation — better patterns, cleaner code, or missed optimizations
- If issues are found, fix them before committing. If trade-offs exist, note them to the user.

## Phase Workflow

For each new build phase:

### Step 1: Backlog Review
1. Read CLAUDE.md and BUILD_PHASES.md for the overall architecture vision and phase description
2. Pull the Jira stories under the phase epic
3. Compare Jira stories against BUILD_PHASES.md — identify gaps, missing stories, or scope changes
4. Discuss the backlog with the user — talk through the approach, raise design questions, identify edge cases
5. Update Jira stories and BUILD_PHASES.md as needed based on the discussion
6. Transition the phase epic to In Progress

### Step 2: Design Discussion
1. Before creating any spec documents, discuss the technical approach with the user
2. Raise architectural questions (e.g., where should code live, how does it interact with existing patterns)
3. Identify potential issues early (security, multi-tenancy, performance, extensibility)
4. Align on the approach before writing anything down
5. For large phases, agree on sub-phase breakdown (e.g., Phase 6A, 6B, 6C)

### Step 3: Spec Creation
1. Create the requirements document — present to user for review
2. After requirements are approved, create the design document — present to user for review
3. Before moving to tasks, do a thorough gap analysis of requirements + design — look for missing edge cases, better approaches, or things we forgot
4. After design is approved (with any fixes from the gap analysis), create the tasks document
5. Tasks should be broken into small, reviewable PRs (~10-15 files max per PR)

### Step 4: Execution — MANDATORY INCREMENTAL WORKFLOW
1. Execute ONE task group at a time (one numbered top-level task from tasks.md)
2. After each task group: build, run tests, verify everything passes
3. Commit the task group with a clear message describing what was added
4. **STOP and present the commit to the user for review** — list the files changed and summarize what was done
5. **DO NOT proceed to the next task group until the user says to continue**
6. At natural PR boundaries (every 2-3 task groups, or ~10-15 files), push and create a PR
7. Before the final PR merge, do a thorough code review — check for gaps, edge cases, code quality

**CRITICAL**: Never execute all tasks in a single pass. The user MUST be able to review each increment before the next one starts. If the user says "proceed" or "continue", that means execute the NEXT task group only — not all remaining tasks.

### Step 5: Completion
1. After all PRs are merged, switch to main and pull
2. Update Jira — transition stories and epic to Done
3. Commit any spec files or steering file updates that aren't yet committed

Never skip the backlog review step. Never create a spec without first discussing the stories with the user. Never skip the design discussion — architectural decisions made early save rework later.

## Git Workflow

- Never commit directly to main. Always work from a feature branch.
- Branch naming: `phase-{number}/{short-description}` (e.g., `phase-1/solution-structure`, `phase-3/base-repository`)
- Commit frequently after each sub-step that compiles and works. Small commits with clear messages.
- Merge to main only when the phase is verified and complete.
- Push branches with `-u` flag to set up remote tracking.
- When giving PR info, put the title and the description each in its own fenced code block (so they have a copy button), with the compare URL above them.
- Keep PRs small and reviewable. Aim for ~10-15 files max per PR. Break large phases into multiple PRs at natural boundaries (e.g., entities in one PR, EF configs in another, tests in another). The user needs to be able to read and comprehend every PR.

## Jira Project

- Project key: GU
- URL: https://prosbeck.atlassian.net
- Epics map to build phases (GU-1 = Phase 0, GU-2 = Phase 1, etc.)
