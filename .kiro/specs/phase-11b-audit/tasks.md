# Tasks: The audit module (GU-39)

Requirements and design approved (2026-12-22); the gap analysis is design §12. One numbered task at a time, then stop for Rob's review.

## PR 1 (39A-1): the events follow-up

- [x] 1. The user's name, the delivery context, the scope-wide check, every migrator
  - [x] 1.1 `UserName` on `OutboxEventRecord`, `OutboxClaim` and `OutboxEventDto`; `OutboxModel` column; the store writes and reads it; migrations (Project Tracker, auth, the test host)
  - [x] 1.2 `OutboxEventBus` captures the signed-in user's name (only when the event's user is them)
  - [x] 1.3 `IEventDeliveryContext` and `EventDelivery`: set by the worker around a delivery, and by the buses around request listeners
  - [x] 1.4 `IScopeWideAuthorizer` and `ScopeWideAccess` (renamed), the auth module's `ScopeWideAuthorizer`, `EventsService` on it
  - [x] 1.5 `MigrationStartupHostedService` runs every `IDatabaseMigrator` in order
  - [x] 1.6 The Events page shows `userName` (the member lookup removed)
  - [x] 1.7 Unit, integration and Vitest updates; all suites green; push
  - **Stop: Rob reviews PR 1. Open the PR.**

## PR 2 (39A-2): the audit module

- [x] 2. The module and its data
  - [x] 2.1 The projects `GroundUp.Audit.Core` and `GroundUp.Audit.Data.Postgres` in the solution and the layer rules (`GroundUp.Audit` and `GroundUp.Audit.Api` in task 3, with their code)
  - [x] 2.2 `AuditEntryDto`, `AuditRecord`, `AuditActions`, `IAuditRepository` (`AuditDescription` and `IAuditService` in task 3, with the service)
  - [x] 2.3 `AuditDbContext`, `AuditEntry` and its configuration, the design-time factory, the migration with its own history table, `AuditDatabaseMigrator`, `PostgresAuditRepository` (insert on conflict nothing, history, the list with a field map), `AddGroundUpAuditPostgres`
  - [x] 2.4 Integration tests on Postgres (insert once, history order, the list's filters, a second database, the migrator)
- [x] 3. Writing and reading
  - [x] 3.1 The projects `GroundUp.Audit` and `GroundUp.Audit.Api` (solution, layer rules); `AddGroundUpAudit` and `AuditBuilder` (`Record<TDto>`, `Event<TEvent>`); the three listeners; `AuditEntryRequestedEvent`; `AuditService` (`LogAsync`, `HistoryAsync`, `ListAsync`); the retention sweep
  - [x] 3.2 `audit.read`: `AuditPermissionKeys`, `PermissionKeysAuth.AuditRead`, `AuditPermissionDefinitions`; `AuditController` (found by MVC from the referenced assembly; no registration needed)
  - [x] 3.3 Unit tests and integration tests through the outbox (one entry with the name, a redelivery, a rolled-back `LogAsync`, the API's three answers); the key counts
  - [x] 3.4 All suites green; push
  - **Stop: Rob reviews PR 2. Open the PR.**

## PR 3 (39B): the sample

- [x] 4. Project Tracker's API
  - [x] 4.1 Registration; `ProjectService` update and delete on `SaveAndPublishAsync` with changes and the key change's manual entry
  - [x] 4.2 `GET /api/issues/{key}/history`
  - [x] 4.3 Integration tests (an issue's History, the key change entry, History 404, another organization's entries)
- [ ] 5. The web app
  - [ ] 5.1 `src/api/audit.ts`; `IssueHistory` and `issueHistoryLines` under the issue's form; refresh
  - [ ] 5.2 The Audit log page at `/{org}/admin/audit` and `/system/admin/audit`, the menu entries, `PermissionKeys.AuditRead`
  - [ ] 5.3 Vitest; `e2e/audit.spec.ts`; TESTING.md Part 19 "Audit" (placeholders to 20 and 21)
  - [ ] 5.4 BUILD_PHASES.md: GU-39 and Phase 11 done; tick this list
  - [ ] 5.5 All suites green; push
  - **Stop: Rob reviews PR 3. Open the PR.**
- [ ] 6. After the merge: switch to main and pull; GU-39 and GU-10 to Done with comments; the next story (Notifications with Background jobs, GU-44 and GU-45)