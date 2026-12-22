# Requirements: The transactional outbox for events (GU-125)

The first story of Phase 11 (GU-10). Today an event can be lost: a service saves a change, then publishes the event, and if the API stops in between, the change is kept and the event is gone. A listener that fails is logged and never tried again. Audit (GU-39), webhooks and the distributed bus (Phase 23) must not lose events. GU-125 adds the outbox: the event is saved in the same database write as the change, and a worker delivers it, retries a failed listener and records each result. It is the foundation the later options build on, not a stopgap: a message broker (Phase 23) is fed from the same outbox.

**Today:**
- `GroundUp.Events`: `IEvent` (EventId, OccurredAt, TenantId, UserId), `BaseEvent`, `EntityCreatedEvent<T>`, `EntityUpdatedEvent<T>` (the record after the change only), `EntityDeletedEvent<T>`, `SettingChangedEvent`. `InProcessEventBus` resolves every `IEventHandler<T>` and runs them one after another in the request; a failure is logged and dropped. Publishing and each listener have a span (GU-123).
- `BaseService.PublishEventSafelyAsync` publishes after the repository has saved; a failure to publish does not fail the operation.
- Listeners in use: three permission cache listeners (`UserRoleChangedHandler`, `RolePolicyChangedHandler`, `PolicyPermissionChangedHandler`), the settings cache listener, three enterprise listeners (realm settings, console rights, an accepted invitation). Project Tracker has none; its tests record the issue events (`IssueEventRecorder`).
- `IUnitOfWork.ExecuteInTransactionAsync` exists (auth's `AuthDbContextUnitOfWork`). Three database contexts: the framework's (`GroundUpDbContext`), auth's (`AuthDbContext`) and Project Tracker's (`ProjectTrackerDbContext`), in one database by default. Table names start with the module (`AuthMemberships`); the framework's own have no prefix (`SettingDefinitions`).
- `BackgroundRun` (GU-123) gives background work its own correlation ID, span and log scope.

## Decisions (backlog review and design discussion with Rob, 2026-12-21)

| # | Decision |
|---|---|
| D1 | **Build our own outbox behind `IEventBus`,** not a library (MassTransit v9 needs a commercial license; Wolverine and CAP bring their own listener model). It is the foundation for later: a broker package (Phase 23) delivers from the same outbox. |
| D2 | **The delivery is chosen at setup.** The app picks how events are delivered when it registers the events module: immediately in the request (today), through the outbox, and later a broker. Services that publish and the listeners do not change with the choice. |
| D3 | **Immediate listeners stay immediate.** The cache listeners keep running in the request, so a permission or setting change applies on the next request. A listener that must not miss an event opts in to the outbox. With the outbox on, only the events that have a durable listener are stored by default; an app can store every event (Project Tracker does, for its Events page) or leave out event types (Rob, 2026-12-21: not every system needs every event). |
| D4 | **A transaction helper** in `BaseService` saves the change and writes the event in one database transaction. A publish outside it still works, without the guarantee. The issue service and the framework's services that publish use the helper. |
| D5 | **One outbox per database context,** with the same shape from the framework. Tables start with the module, as the others do: `AuthOutboxEvents` and `AuthOutboxDeliveries`, Project Tracker's (its context holds the framework's tables, so the framework's outbox is the app's) `ProjectTrackerOutboxEvents` and `ProjectTrackerOutboxDeliveries`. One worker reads them all. |
| D6 | **The worker runs inside the app** (a hosted service), started with it; nothing else to deploy. Several copies of the app never deliver the same event twice. |
| D7 | **Changed fields on `EntityUpdatedEvent`:** each changed field's name, old value and new value, worked out by comparing the record before and after (the DTOs, not the database rows). An app can leave fields out. |
| D8 | **Delivered events are kept 30 days** (configurable), then deleted by the worker. Failed ones are kept until retried or dismissed. |
| D9 | **Who sees events:** an organization's admins see its events; a system admin sees all. The full content is shown to them (sample data). |
| D10 | **Two parts:** 125A the framework (probably two PRs), 125B the sample's Events page, Dev tools switches, TESTING.md and e2e (one PR). The demo need not be ready when GU-125 closes; it is complete with GU-39. |

## Requirements

### Requirement 1: Choosing the delivery (setup)
1. `AddGroundUpEvents()` alone keeps today's behaviour: every listener runs in the request, nothing is stored.
2. An option turns the outbox on (for example `AddGroundUpEvents(events => events.UseOutbox())`); each data project that should hold an outbox registers it for its context.
3. A later delivery (a broker package) plugs into the same option without changes to services or listeners.
4. With the outbox off, a listener that opted in to the outbox runs in the request like the others, so an app works with either choice.
5. Which events are stored is chosen at setup: those with a durable listener (the default), or every event, less the types the app leaves out. An event that is not stored costs nothing extra (no write, nothing to fail) and its immediate listeners run as today.

### Requirement 2: Writing an event to the outbox
1. With the outbox on, a published event is stored when it has a durable listener, or when the app stores every event and has not left its type out (R1.5): its id, type, tenant, user, the correlation ID and trace of the request, when it happened, its content as JSON, and the record it is about when there is one (type and id, for example `Issue` and its id, with a label such as `WEB-12`).
2. Published through the transaction helper, the event row and the change are saved together: if either fails, neither is saved.
3. A publish that is not in a transaction stores the event right away in the default outbox.
4. Immediate listeners run when the event is published, as today, whether or not the outbox is on.

### Requirement 3: Listeners that use the outbox
1. A listener opts in to the outbox in its registration or by its type (the design picks one); it is called by the worker, not in the request.
2. Each such listener has its own delivery record per event: attempts, the last error, delivered at.
3. A listener that succeeded is never called again for that event, even when another listener of the same event is retried.
4. A listener receives the event's tenant, user and correlation ID as the current context, so tenant-scoped repositories and logs work as in a request.

### Requirement 4: The worker
1. Starts with the app and stops with it; checks for waiting events about every second, and at once when an event is written in the same process.
2. Takes a few events at a time; two copies of the app never take the same delivery (row locking).
3. Retries a failed delivery with growing waits, up to a set number of attempts (default 10); then the delivery is Failed and the event shows Failed.
4. An event is Delivered when all its outbox listeners succeeded; with none, it is Delivered when written (it is kept for the Events page).
5. Each delivery runs as a `BackgroundRun` with its own span, linked to the trace of the request that published the event, and logs carry the original correlation ID.
6. Deletes Delivered events older than the retention (default 30 days).
7. If the app stops mid-delivery, the delivery is picked up again after a timeout; a listener may therefore be called again for an event whose result was not recorded, so listeners must be idempotent by event id (documented, and Audit is, GU-39).

### Requirement 5: The transaction helper
1. `BaseService` offers a method that runs the repository call and the publish in one transaction on the repository's context, and returns the repository's result.
2. If the repository call fails (a failed `OperationResult`), nothing is published and the transaction is rolled back.
3. `IssueService` create, update and delete use it; the framework's services that publish entity events use it where their context has an outbox.

### Requirement 6: Changed fields
1. `EntityUpdatedEvent<T>` carries the changed fields: name (as the API names it, camelCase), old value, new value.
2. A framework helper works them out from the DTO before and after; fields can be left out per type.
3. An update that changes nothing still publishes, with no changed fields (as today).
4. `IssueService.UpdateAsync` fills them; the description is included.

### Requirement 7: The outbox tables
1. Each data project with an outbox maps the framework's two entities to its own tables (D5) and adds them in its migrations.
2. The framework's context, auth's and Project Tracker's each get an outbox.

### Requirement 8: Reading and retrying events (API)
1. A framework endpoint lists events with `FilterParams` (type, status, record, date range, correlation ID), newest first, across the app's outboxes.
2. One event with its content and each listener's delivery.
3. Retrying a Failed delivery (attempts start again) and dismissing it.
4. New permission keys: reading events and retrying them. An organization's admins hold them for its events; a system admin for all. Without them: 403 (to retry) or the events are not listed.

### Requirement 9: The sample (125B)
1. An **Events** page in the organization's admin area on `ListTable` with column filters: type, record, who, when, status, attempts; an event opens with its content and each listener's result, with Retry for a Failed delivery.
2. Dev tools switches, Development only (as the dev mailbox): pause delivery (the worker takes nothing; a change is saved and its event waits) and resume; make an outbox listener fail its next N deliveries.
3. A small Project Tracker listener that uses the outbox, so the demo has something responding before Audit (the design proposes one).
4. TESTING.md Part 18 "Events" and e2e walk the demo: an issue change shows a Delivered event; paused, it waits and is delivered once on resume; a failing listener is retried and then delivered once.

### Requirement 10: Tests
1. Unit: the changed-fields helper; the retry waits; the worker's choice of deliveries; the setup choice (outbox off: opted-in listeners run in the request).
2. Integration (framework, Testcontainers): a rolled-back change leaves no event; an event saved while the worker is stopped is delivered once when it starts; two workers deliver once; a failing listener is retried, then Failed after the limit, and Retry delivers it; a succeeded listener is not called again; the tenant and correlation ID reach the listener; retention deletes old Delivered events only; the permissions on the endpoints.
3. Integration (Project Tracker): an issue create, update and delete each produce one event in `ProjectTrackerOutboxEvents` with the changed fields on update.
4. e2e and TESTING.md (Requirement 9.4).

## Out of scope
Message brokers (Phase 23, GU-55); live refresh (GU-155); the audit module (GU-39); scheduled or delayed events; workflows and sagas; moving the immediate cache listeners to the outbox.
