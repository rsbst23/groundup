# Tasks: The transactional outbox for events (GU-125)

Requirements and design approved (2026-12-21); the gap analysis is design §10. One numbered task at a time, then stop for Rob's review.

## PR 1 (125A-1): the outbox

- [x] 1. The events module's outbox (no database yet)
  - [x] 1.1 `IDurableEventHandler<T>`; `InProcessEventBus` runs durable listeners after the immediate ones (the outbox off, R1.4)
  - [x] 1.2 `EventsOptions`, `UseOutbox(...)` with `OutboxOptions` (intervals, attempts, lease, retention, `Store` Listened/All, `Skip<T>()`, `RunInBackground`); `EventTypeNames`; `IEntityEvent` on the three entity events
  - [x] 1.3 `IOutboxStore` and its records; `OutboxScope` (async-local; after-commit work)
  - [x] 1.4 `OutboxEventBus` (not stored: as today; stored: the row and its deliveries, in the scope or in the default store; immediate listeners after the commit; the wake signal)
  - [x] 1.5 `OutboxDispatcher` and `IOutboxDispatcher.DeliverDueAsync()` (claim, context, `BackgroundRun` linked to the stored trace, `IOutboxDeliveryFilter`, record, retry waits, retention, `IOutboxControl.Paused`, starts after `ApplicationStarted`, a cancelled delivery is not an attempt); `TimeProvider`
  - [x] 1.6 `AmbientIdentity` (Core); `JwtCurrentUser` reads it without an HTTP request
  - [x] 1.7 Unit tests (design §8: the bus, the dispatcher with a substitute store, the retry waits, the setup choices)
- [x] 2. The Postgres outbox
  - [x] 2.1 `OutboxModel.Apply(builder, module)`; `GroundUpDbContext.OutboxModule` and the call in `OnModelCreating`; `AuthDbContext` applies it with `Auth`
  - [x] 2.2 `PostgresOutboxStore<TContext>` (insert by SQL in the transaction or a scope of its own; claim with `FOR UPDATE SKIP LOCKED`; record; retention; queries with a field map); `AddGroundUpOutboxStore<TContext>`, registered by `AddGroundUpPostgres` and `AddGroundUpAuthPostgres`
  - [x] 2.3 `DbContextUnitOfWork<TContext>` (opens the `OutboxScope`, after-commit work, rollback on a failed result); `AuthDbContextUnitOfWork` derives from it
  - [x] 2.4 Migrations: auth's, the test host's, Project Tracker's
  - [x] 2.5 Integration tests (design §8, the framework list)
  - [x] 2.6 All suites green; push
  - **Stop: Rob reviews PR 1. Open the PR.**

## PR 2 (125A-2): using it

- [x] 3. Changed fields and the helper, in Project Tracker
  - [x] 3.1 `FieldChange`, `EntityChanges.Between`, `EntityUpdatedEvent<T>.Changes`
  - [x] 3.2 `BaseService.SaveAndPublishAsync`
  - [x] 3.3 Project Tracker: `UseOutbox(o => o.Store = OutboxStoring.All)`; `IssueService` create, update (with the changes) and delete on the helper, with the record label
  - [x] 3.4 Unit tests (`EntityChanges`, the helper) and Project Tracker integration tests (one event per change, the changes, one transaction)
- [x] 4. Reading and retrying events
  - [x] 4.1 `EventsPermissionKeys`, `IEventsAuthorizer`, `AllowAllEventsAuthorizer`; auth's `EventsAuthorizer`, the keys' definitions, Tenant Admin and System Admin get them
  - [x] 4.2 `EventsService` (list across the stores, one, retry, dismiss)
  - [x] 4.3 `EventsController` with the pagination headers
  - [x] 4.4 Unit and integration tests (the merge, the three authorizer answers, another organization's events never listed)
  - [x] 4.5 All suites green; push
  - **Stop: Rob reviews PR 2. Open the PR.**

## PR 3 (125B): the sample

- [ ] 5. The responder and Dev tools (API)
  - [ ] 5.1 `IssueAssignedNotice` (created with an assignee, or `assigneeId` changed; one mail per event id), registered with the dev mailbox
  - [ ] 5.2 Dev tools: `/api/dev/events` pause, resume, faults (`DevListenerFaults : IOutboxDeliveryFilter`)
  - [ ] 5.3 Project Tracker integration tests (the mail once, paused, two faults then delivered)
- [ ] 6. The Events page
  - [ ] 6.1 `src/api/events.ts`, the event filters, `/{org}/admin/events` on `ListTable` with the event beside the list (content, listeners, Retry, Dismiss); the admin menu entry
  - [ ] 6.2 The Dev tools panel (Development only)
  - [ ] 6.3 Vitest; `e2e/events.spec.ts`; TESTING.md Part 18 "Events"
  - [ ] 6.4 BUILD_PHASES.md: GU-125 done; tick this list
  - [ ] 6.5 All suites green; push
  - **Stop: Rob reviews PR 3. Open the PR.**
- [ ] 7. After the merge: switch to main and pull; GU-125 to Done with a comment; GU-39 next
