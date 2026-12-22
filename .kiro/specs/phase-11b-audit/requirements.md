# Requirements: The audit module (GU-39)

The second story of Phase 11 (GU-10), on top of the outbox (GU-125). The audit module keeps a trail of what changed, who changed it and when, from the events the app already publishes, plus manual entries for business actions that are not a record change. In Project Tracker it answers events visibly: History on each issue and an Audit log page.

**Today (after GU-125):**
- Events go through the outbox when the app uses it (`UseOutbox`); a durable listener (`IDurableEventHandler<T>`) is called by the worker with the event's tenant, user id (`AmbientIdentity`) and correlation ID; it may be called again for the same event (idempotent by event id).
- `EntityCreatedEvent<T>` carries the record, `EntityUpdatedEvent<T>` the record and its `Changes` (field, old value, new value, camelCase), `EntityDeletedEvent<T>` only the id. All three carry the record type, id and label (`IEntityEvent`).
- The outbox row has the user's id, not their name. `BaseService.SaveAndPublishAsync` saves a change and its event together.
- `IssueService` publishes through `SaveAndPublishAsync`; `ProjectService` publishes after the save (`PublishEventSafelyAsync`), without the changes.
- `events.read` works through `IEventsAuthorizer` (Core): held at the system, every event; at an organization, its events. The auth module implements it.
- At startup the app migrates only its own context (`IDatabaseMigrator`, one); auth's migrations are applied by hand until GU-104.
- There is no framework event for "a member was removed".

## Decisions (backlog review and design discussion with Rob, 2026-12-22)

| # | Decision |
|---|---|
| D1 | **Opt-in at setup:** `AddGroundUpAudit(audit => audit.Record<IssueDto>())`, no attribute; DTOs stay clean. The same builder audits selected other events: `audit.Event<TEvent>(describe)`. |
| D2 | **Project Tracker audits issues and projects** for now; auth's records later. |
| D3 | **Who:** the user's id and their name as it was at the change, captured when the event is published. The outbox stores the name next to the id; a durable listener reads the event's details (user id and name, tenant, correlation ID, when) from a delivery context. |
| D4 | **Manual entries through the outbox:** `IAuditService.LogAsync` publishes an audit-entry event, which the audit listener writes, so inside a transaction the change and its entry are saved together or not at all. Project Tracker writes one: a project's key change. |
| D5 | **What an entry holds:** created, the record; updated, the changed fields; deleted, only that it was deleted; a manual entry, its action, description and optional details. Keyed by the event id: a redelivered event is never written twice. |
| D6 | **History** is Project Tracker's `GET /api/issues/{key}/history`, for anyone who may read the issue (it checks, then asks `IAuditService.HistoryAsync`). The framework's `GET /api/audit` needs `audit.read`. |
| D7 | **One scope-wide check:** the events authorizer becomes a general one in Core (held at the system: everything; at an organization: its own), used by `events.read` and `audit.read`. |
| D8 | **Field names and values in words** are the web app's: `priority` 1 → 4 is "Priority from High to Lowest"; the assignee by name. |
| D9 | **Kept forever by default;** an optional retention. |
| D10 | **Projects** `GroundUp.Audit`, `GroundUp.Audit.Core`, `GroundUp.Audit.Data.Postgres`; a plain database context (no outbox, soft delete or bootstrap tables) on the app's database by default or its own connection string; table `AuditEntries`. |
| D11 | **Startup migrations:** the startup migration runs every registered migrator; the audit module registers one for its context. Auth stays manual (GU-104). |
| D12 | **Framework events:** `audit.Event<TEvent>` is built and tested; the sample uses it only for its own manual entry, as no framework event (such as a member removed) exists yet. |
| D13 | **Two parts:** 39A the framework; 39B the sample. |

## Requirements

### Requirement 1: The user's name with each event (GU-125 follow-up)
1. The outbox stores the publishing user's name next to their id (from the signed-in user when published, or the event's own when it sets one), in a new column of each outbox (migrations for the three contexts).
2. While a durable listener runs, `IEventDeliveryContext` gives the event's id, user id and name, tenant, correlation ID and when it happened. With the outbox off (listeners in the request), it gives the same from the request.
3. The Events page shows the name.

### Requirement 2: Setup
1. `AddGroundUpAudit(audit => ...)` registers the module's services; `audit.Record<TDto>()` audits that record type's created, updated and deleted events; `audit.Event<TEvent>(describe)` audits another event with a description made from it.
2. `AddGroundUpAuditPostgres(connectionString)` registers its context and migrator (the app's connection string or another).
3. Audit works with or without the outbox; without it, entries are written in the request after the change (no guarantee).
4. Registering only the module, without auditing anything, writes no entries.

### Requirement 3: The entries
1. An entry has: the event id (unique), tenant, user id and name, when, correlation ID, record type, id and label, action (Created, Updated, Deleted, or a manual action name), a description for manual and framework events, and the values as JSON (the record for Created, the changes for Updated, details for manual).
2. The audit listener writes one entry per audited event; the same event delivered again adds nothing.
3. A failure to write is retried by the outbox and never fails the change (the change is saved before the listener runs).

### Requirement 4: Manual entries
1. `IAuditService.LogAsync(action, record, description, details)` publishes an audit-entry event (tenant, user and correlation ID from the request).
2. Inside a unit of work it is stored with the change; when the transaction rolls back, no entry is written.
3. Project Tracker writes "changed the project key from {old} to {new}" when a project's key changes.

### Requirement 5: Reading entries
1. `IAuditService.HistoryAsync(recordType, recordId, page)`: one record's entries, oldest first, for a caller who already checked access.
2. `GET /api/audit` with `FilterParams` (fields `recordType`, `recordId`, `recordLabel`, `action`, `userId`, `userName`, `occurredAt`, `correlationId`), newest first, paging headers; the caller sees the entries `audit.read` allows (system: all; organization: its own; else none).
3. `audit.read` is defined with its texts in the auth module; Tenant Admins and System Admins hold it as built-in admins.

### Requirement 6: The scope-wide check
1. `IEventsAuthorizer` and `EventsAccess` become a general check in Core used for `events.read`, `events.retry` and `audit.read`; the events service keeps its behaviour.

### Requirement 7: Startup migrations
1. The startup migration runs every registered `IDatabaseMigrator`, the app's first; the audit module registers one for its context, so `AuditEntries` is created when the app starts.
2. A migrator failing stops the startup with its error, as today.

### Requirement 8: Project Tracker
1. `AddGroundUpAudit(audit => audit.Record<IssueDto>().Record<ProjectDto>())`, on the app's database.
2. `ProjectService` update and delete use `SaveAndPublishAsync` with the changes (create as today, with the record); a key change also logs the manual entry in the same transaction.
3. `GET /api/issues/{key}/history`: 404 as the issue's page for someone who may not read it.
4. **History** under the issue's form (the section beside the list and the full page): "Erin changed Priority from High to Lowest · 3:42 pm", "Dana created the issue", newest first, with the field labels and values in words, the assignee by name, a long description shown as "changed the description".
5. **Audit log** in the organization's and the system's administration (`audit.read`), on `ListTable`: When, Who, Action, Record, Details; filters Who (contains), Record type, Action, Record (contains), When, Correlation ID; it refreshes as Events does.
6. A paused or failing delivery (GU-125's Dev tools) delays the History line until the event arrives.

### Requirement 9: Tests and the manual guide
1. Unit: the listener (each event kind, the description of a framework event, nothing for an unaudited type), `LogAsync` (publishes, nothing on a failed save), the History words (Vitest).
2. Integration (framework, Postgres): an audited change writes one entry with the user's name; a redelivery writes nothing; a rolled-back manual entry writes nothing; a separate connection string; the audit API's three answers; the startup migrator creates the table.
3. Integration (Project Tracker): an issue's create, update and delete in its History; a project key change's manual entry; History refused like the issue; another organization's entries never listed.
4. e2e and TESTING.md Part 19 "Audit": History after changes; paused delivery delays the line; the Audit log with a filter and the manual entry.

## Out of scope
Auditing auth's records and events (later); a framework event for member removal; exporting the audit log; tamper-evidence (hash chains); live refresh (GU-155); auth's migrations at startup (GU-104).
