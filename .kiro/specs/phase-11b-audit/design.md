# Design: The audit module (GU-39)

Requirements: `requirements.md` (approved 2026-12-22).

## 0. A finding that adjusts the requirements

- **A fourth project, `GroundUp.Audit.Api` (D10).** `GET /api/audit` is a controller, and controllers live in an API project (the layer rules; `GroundUp.Auth.Api` is the same split). Putting it in `GroundUp.Api` would make the core API depend on an optional module. So: `GroundUp.Audit.Core`, `GroundUp.Audit`, `GroundUp.Audit.Data.Postgres` and `GroundUp.Audit.Api`, each added to `LayerRulesTests` (ModuleCore, Services, DataProvider, Api).

## 1. The pieces

| Project | Adds |
|---|---|
| `GroundUp.Core` | `IScopeWideAuthorizer` and `ScopeWideAccess` (renamed from `IEventsAuthorizer` / `EventsAccess`, R6); `AuditPermissionKeys.Read` (`audit.read`) |
| `GroundUp.Events` | `IEventDeliveryContext` and `EventDelivery` (async-local, R1.2); `OutboxEventRecord`, `OutboxClaim` and `OutboxEventDto` gain `UserName` |
| `GroundUp.Data.Postgres` | the `UserName` column (`OutboxModel`); the store writes and reads it |
| `GroundUp.Services` | `MigrationStartupHostedService` runs every `IDatabaseMigrator` (R7); `EventsService` on `IScopeWideAuthorizer` |
| `GroundUp.Auth.*` | `ScopeWideAuthorizer` (was `EventsAuthorizer`); `audit.read` in `PermissionKeysAuth` and an `AuditPermissionDefinitions` provider |
| `GroundUp.Audit.Core` | `AuditEntryDto`, `AuditRecord`, `AuditAction`; `IAuditService`; `IAuditRepository` |
| `GroundUp.Audit` | `AddGroundUpAudit(...)` and `AuditBuilder`; `RecordAuditListener<TDto>`, `EventAuditListener<TEvent>`, `ManualAuditListener`; `AuditEntryRequestedEvent`; `AuditService`; the optional retention sweep |
| `GroundUp.Audit.Data.Postgres` | `AuditDbContext` (plain), `AuditEntry` and its configuration, `PostgresAuditRepository`, migrations, `AuditDatabaseMigrator`, `AddGroundUpAuditPostgres(connectionString)` |
| `GroundUp.Audit.Api` | `AuditController` (`GET /api/audit`) |
| Project Tracker | the registration; `ProjectService` update and delete on `SaveAndPublishAsync` with the key change's manual entry; `GET /api/issues/{key}/history`; History and the Audit log page |

## 2. The user's name, and the delivery context (R1)

- **Captured at publish:** `OutboxEventBus` takes the name from `ICurrentUser.DisplayName` when the event's user is the signed-in user (else null), into the new `UserName` column of each outbox (a migration for Project Tracker's, auth's and the test host's). No name is stored for a system event.
- **`IEventDeliveryContext`** (singleton over the async-local `EventDelivery.Current`): `EventId`, `UserId`, `UserName`, `TenantId`, `CorrelationId`, `OccurredAt`. The worker sets it from the claim around each delivery; with the outbox off, `InProcessEventBus` (and the outbox bus for not-stored events) sets it from the request around the listeners. Outside a delivery it is null.
- **The Events page** shows `userName`, else "System" for no user; the member lookup is removed.

## 3. Setup (R2)

```csharp
builder.Services.AddGroundUpAudit(audit => audit
    .Record<IssueDto>()
    .Record<ProjectDto>()
    .Event<SomeFrameworkEvent>(e => new AuditDescription("member.removed", new AuditRecord("Member", e.UserId.ToString(), e.Name), $"removed {e.Name}")));
builder.Services.AddGroundUpAuditPostgres(connectionString);   // the app's database, or another
```

- `Record<TDto>()` registers `RecordAuditListener<TDto>` as the durable listener of `EntityCreatedEvent<TDto>`, `EntityUpdatedEvent<TDto>` and `EntityDeletedEvent<TDto>` (by type, so the outbox can name it).
- `Event<TEvent>(describe)` registers `EventAuditListener<TEvent>` and the description function (a singleton map by event type).
- `AddGroundUpAudit` always registers `ManualAuditListener` (for `AuditEntryRequestedEvent`), `IAuditService`, and the options (`Retention`, null by default).
- `AddGroundUpAuditPostgres` registers `AuditDbContext` on the given connection string, `IAuditRepository`, and `AuditDatabaseMigrator` as an `IDatabaseMigrator`.

## 4. Writing entries (R3, R4)

- **The listeners** turn an event into an `AuditEntryDto` with the delivery context's who, when and correlation ID:

| Event | Action | Values |
|---|---|---|
| `EntityCreatedEvent<T>` | `created` | the record (JSON) |
| `EntityUpdatedEvent<T>` | `updated` | the changes (`[{ field, oldValue, newValue }]`) |
| `EntityDeletedEvent<T>` | `deleted` | none |
| `AuditEntryRequestedEvent` | its action | its details |
| another audited event | its description's action | its description's details |

  The record is the event's (`IEntityEvent`: type, id, label) or the description's.
- **`IAuditRepository.AddAsync`** inserts with `ON CONFLICT ("EventId") DO NOTHING` (provider SQL, in `PostgresAuditRepository`): a redelivered event adds nothing. It saves on the audit context, after the change (which is already committed), so an audit failure is a failed delivery, retried by the outbox, and never fails the change.
- **`IAuditService.LogAsync(action, record, description, details)`** publishes `AuditEntryRequestedEvent` (`IEntityEvent`, so the Events page shows its record) through the event bus: inside a unit of work it is stored in the same transaction, and nothing is written when it rolls back.

## 5. The table (R3.1)

`AuditEntries`: `Id` (uuid v7), `EventId` (unique), `TenantId?`, `UserId?`, `UserName?` (200), `OccurredAt`, `CorrelationId?` (100), `RecordType?` (200), `RecordId?` (100), `RecordLabel?` (200), `Action` (100), `Description?` (1,000), `Values` (jsonb, null). Indexes: (`TenantId`, `OccurredAt`), (`RecordType`, `RecordId`, `OccurredAt`), (`CorrelationId`), (`UserId`). Not a tenant entity: the API filters by the authorizer's answer.

## 6. Reading entries (R5, R6)

- **`IScopeWideAuthorizer.AccessAsync(key)`** (Core, the events one renamed): system, all; organization, its own; else none. The auth module's `ScopeWideAuthorizer` checks the key given; the default allows all.
- **`IAuditService.HistoryAsync(recordType, recordId, FilterParams)`**: the record's entries, oldest first, no access check (the caller's).
- **`IAuditService.ListAsync(FilterParams)`**: newest first, fields `recordType`, `recordId`, `recordLabel`, `action`, `userId`, `userName`, `occurredAt`, `correlationId` (the list pipeline with a field map), only what `audit.read` allows (an empty page without it).
- **`AuditController`**: `GET /api/audit` with the pagination headers.
- **`audit.read`**: `AuditPermissionDefinitions` in `GroundUp.Auth.Core` (registered by `AddGroundUpAuth`, like the events keys); built-in admins hold it.

## 7. Startup migrations (R7)

`MigrationStartupHostedService` runs `GetServices<IDatabaseMigrator>()` in registration order (the app's from `AddGroundUpPostgres` first, then the audit module's); a failure stops the startup as today. `AuditDatabaseMigrator` migrates `AuditDbContext`, whose migrations history table is its own (`__AuditMigrationsHistory`), so it never mixes with the app's when they share a database.

## 8. Retention (R9 of the decisions, D9)

`AuditOptions.Retention` null: kept forever. Set: a hosted sweep deletes older entries once a day (a `BackgroundRun`).

## 9. Project Tracker (R8)

- **Registration:** `AddGroundUpAudit(a => a.Record<IssueDto>().Record<ProjectDto>())`, `AddGroundUpAuditPostgres(connectionString)`, `AddGroundUpAuditApi()` if one is needed for the controller (as `AddGroundUpAuthApi`).
- **`ProjectService`:** update: the access level change stays first, outside, with its compensation (it is auth's data); then `SaveAndPublishAsync` on `IProjectTrackerUnitOfWork` with the repository update, `EntityChanges.Between(before, after)`, the key as label, and inside the save, when the key changed, `LogAsync("project.key-changed", record, $"changed the project key from {old} to {new}", { old, new })`. Delete: the scope and settings first, as now; then the repository delete and its event in one transaction. Create unchanged.
- **`GET /api/issues/{key}/history`:** `IssueService.HistoryAsync(key)` resolves the issue as `GetAsync` does (404 the same way), then `IAuditService.HistoryAsync("Issue", id)`.
- **The web app:**
  - `src/api/audit.ts`: `listAudit(state)`, `issueHistory(key)`.
  - `IssueHistory` under the issue's form (`IssueDetail`, so the section and the full page): newest first; `issueHistoryLines(entry)` turns an entry into "Erin changed Priority from High to Lowest" (the issue's field labels and `issueLabels`; `assigneeName` shown, `assigneeId` hidden; `description` as "changed the description"; dates and flags in words); refreshes every 2 seconds while open and after a save, so a delayed delivery shows up.
  - **Audit log** at `/{org}/admin/audit` and `/system/admin/audit` (`audit.read`), menu item after Events: When, Who, Action, Record, Details (a short summary; the full values beside the list on click); filters Who (`userName` contains), Record type, Action, Record (contains), When, Correlation ID.
  - `PermissionKeys.AuditRead`.

## 10. Tests (R9)

- **Unit:** the three record events and a manual one into entries (who and correlation from the delivery context); `EventAuditListener` with its description; `LogAsync` publishes and nothing is published for a failed save; the setup registers listeners by type; `MigrationStartupHostedService` runs every migrator in order; the outbox bus stores the name only for the signed-in user; `IEventDeliveryContext` set during a delivery and in the request.
- **Integration (framework, Testcontainers):** an audited change through the outbox writes one entry with the name; a redelivery writes nothing; a rolled-back `LogAsync` writes nothing; a second database by connection string; the audit API (system all, organization own, none); the startup migrator creates `AuditEntries` with its own history table.
- **Project Tracker integration:** an issue's create, update and delete in its History with the changes; a project key change's manual entry with the update's entry; History 404 like the issue; another organization's entries never listed; the Events API's `userName`.
- **Vitest** for `issueHistoryLines` and the Audit log's address; **e2e** `audit.spec.ts` and **TESTING.md Part 19 "Audit"** (the placeholders move to 20 and 21).

## 11. The PRs

1. **39A-1 the events follow-up:** the user's name in the outbox (migrations), `IEventDeliveryContext`, the scope-wide authorizer rename, the startup migrators, the Events page's names; tests.
2. **39A-2 the audit module:** the four projects, listeners, `LogAsync`, the repository and migration, the API and `audit.read`; tests.
3. **39B the sample:** Project Tracker's registration, `ProjectService`, History (API and web), the Audit log page, Vitest, e2e, TESTING.md Part 19, BUILD_PHASES.md.

## 12. Gap analysis (after approval, 2026-12-22)

Each point is a task.

1. **EF tools need a design-time factory for `AuditDbContext`**, as auth's: it reads `GROUNDUP_DESIGN_CONNECTION`, so `dotnet ef migrations add` works for the audit project.
2. **Test hosts migrate the audit context too.** `MigrationStartupHostedService` runs in the test hosts (`AddGroundUpBootstrap`), so the audit migrator creates `AuditEntries` there; the fixtures that migrate by hand (`GroundUpWebApplicationFactory`, `GroundUpAuthWebApplicationFactory`) need nothing new. Checked in Project Tracker's integration tests.
3. **A missing name.** `ICurrentUser.DisplayName` can be null (a user without one): the name stays null and the pages show "user {first 8 of the id}". The email is never used as a name in the audit log.
4. **The order of History** is `OccurredAt`, then the event id: an event delivered late (paused or retried) still takes its place by when it happened.
5. **Old labels.** An entry keeps the record's label at the time (`WS-1` before the key became `WEB`). History finds entries by the record's id, so it shows them all; the Audit log shows the label as it was, which is what an audit trail should say. Documented on the page.
6. **Audit without the outbox:** entries are written in the request after the change by `InProcessEventBus` (durable listeners after the immediate ones); a failure is logged and the change stands. Documented on `AddGroundUpAudit`.
7. **Personal data in entries:** the values hold the record's fields (titles, descriptions, assignee names). Only `audit.read` holders and readers of the record see them; logs never include them.
8. **The renamed authorizer** is a breaking change for an app that implemented `IEventsAuthorizer`; none does yet (only the framework). Noted in the PR.
9. **Registration order** of the migrators: the app's first when `AddGroundUpPostgres` is called before `AddGroundUpAuditPostgres` (both orders work: the tables are separate). Documented.
10. **The key counts** in the catalogue tests (34 → 35) and the web app's `PermissionKeys` test follow `audit.read`.
