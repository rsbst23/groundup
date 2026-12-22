# Design: The transactional outbox for events (GU-125)

Requirements: `requirements.md` (approved 2026-12-21; R9.3 the assignment notice and R4.7 idempotent listeners confirmed by Rob).

## 0. Two findings that adjust the requirements

- **Two outboxes, not three (D5).** An app's database context derives from the framework's `GroundUpDbContext` (Project Tracker's `ProjectTrackerDbContext` does; it holds the framework's tables such as `SettingDefinitions`). So there are two outboxes, the app's and auth's. The tables keep the module-then-purpose names (Rob, 2026-12-21): the module is the context's name without `DbContext`, so `ProjectTrackerOutboxEvents` and `ProjectTrackerOutboxDeliveries` (mapped in `GroundUpDbContext`, created by the app's migrations), and `AuthOutboxEvents` and `AuthOutboxDeliveries`. A context can set another module name (`OutboxModule`).
- **Framework services (R5.3).** Auth's services that publish inside `ExecuteInTransactionAsync` get the guarantee with no change: a publish inside a unit of work joins it (§3). The publishes outside one (some in `PolicyService`, `RoleService`, `ScopeAccessService`, `SettingsService`) keep working without the guarantee; none has a durable listener yet, so they are listed here and left as they are. Moving them is part of the story that first needs a durable listener on them (GU-39 for entity events).

## 1. The pieces and where they live

| Project | Adds |
|---|---|
| `GroundUp.Events` (Core only) | `IDurableEventHandler<T>`; `EventsOptions` and `UseOutbox(...)`; `OutboxEventBus`; `OutboxScope`; `OutboxDispatcher` (the worker); `IOutboxStore` and its records; `EventTypeNames`; `FieldChange` and `EntityChanges`; `IOutboxDeliveryFilter`; `IEntityEvent` on the three entity events |
| `GroundUp.Data.Postgres` | `OutboxEvent` and `OutboxDelivery` mapping (`OutboxModel.Apply(builder, module)`), applied by `GroundUpDbContext` with its `OutboxModule` (the context's name without `DbContext` by default); `PostgresOutboxStore<TContext>`; `DbContextUnitOfWork<TContext>`; `AddGroundUpOutboxStore<TContext>(name)` |
| `GroundUp.Auth.Data.Postgres` | Applies the mapping with the module `Auth`; registers its store; `AuthDbContextUnitOfWork` derives from `DbContextUnitOfWork<AuthDbContext>`; a migration |
| `GroundUp.Core` | `EventsPermissionKeys` (`events.read`, `events.retry`); `IEventsAuthorizer`; `AmbientIdentity` (the user and tenant of background work) |
| `GroundUp.Services` | `BaseService.SaveAndPublishAsync`; `EventsService` (list, one, retry, dismiss); `AllowAllEventsAuthorizer` (no auth module) |
| `GroundUp.Api` | `EventsController` |
| `GroundUp.Auth.*` | `EventsAuthorizer` (the keys); the keys' definitions; `JwtCurrentUser` reads `AmbientIdentity` when there is no HTTP request |
| Project Tracker | `UseOutbox()`; `IssueService` on `SaveAndPublishAsync` with changed fields; the migration; 125B: the Events page, Dev tools, the assignment notice |

The layer rules hold: Events depends on Core only (no EF: the store is an interface); Data.Postgres implements the store; Services and Api go through `EventsService`.

## 2. Setup (R1)

```csharp
builder.Services.AddGroundUpEvents();                                  // today: every listener in the request
builder.Services.AddGroundUpEvents(events => events.UseOutbox());     // the outbox
builder.Services.AddGroundUpEvents(events => events.UseOutbox(o =>    // with options
{
    o.PollInterval = TimeSpan.FromSeconds(1);
    o.BatchSize = 20;
    o.MaxAttempts = 10;
    o.Lease = TimeSpan.FromMinutes(5);
    o.Retention = TimeSpan.FromDays(30);
    o.Store = OutboxStoring.Listened;       // the default; OutboxStoring.All stores every event
    o.Skip<SettingChangedEvent>();          // never stored, even with All
}));
```

- `UseOutbox` registers `OutboxEventBus` as `IEventBus` (instead of `InProcessEventBus`), the dispatcher as a hosted service and the options. A later broker package adds its own option on the same builder (for example `UseRabbitMq(...)`), delivering from the outbox.
- **Which events are stored (R1.5):** with `Listened` (the default) only an event with at least one durable listener is written; with `All` every event is, less the `Skip` types. Project Tracker uses `All` for its Events page. An event that is not stored is published as by `InProcessEventBus`: no write, so nothing extra can fail, and no transaction is needed for it. Turning events off for a whole app is not registering listeners (immediate listeners of the framework's own caches stay, they are part of the modules).
- The stores: `AddGroundUpPostgres<TContext>` registers the app's store (`ProjectTrackerOutboxEvents` in Project Tracker; the default store); `AddGroundUpAuthPostgres` registers auth's. They are registered whether or not the outbox is on (the tables exist either way; empty when off). `UseOutbox` with no store throws at startup with a message naming `AddGroundUpPostgres`.
- **Durable listeners** implement `IDurableEventHandler<T>` (same `HandleAsync` as `IEventHandler<T>`) and are registered as usual: `services.AddScoped<IDurableEventHandler<EntityUpdatedEvent<IssueDto>>, IssueAssignedNotice>()`. With the outbox off, `InProcessEventBus` runs them in the request after the immediate ones (R1.4).

## 3. Publishing (R2, R5)

**`OutboxScope`** (async-local, in Events): the store of the transaction in progress and a list of work for after the commit. `DbContextUnitOfWork<TContext>.ExecuteInTransactionAsync` opens one with its context's store when it begins a transaction (a nested call joins the outer scope, as today's join), runs the after-commit work once the commit succeeds, and drops it on a rollback.

**`OutboxEventBus.PublishAsync(event)`:**
0. Not stored (R1.5): runs the immediate listeners as `InProcessEventBus` and stops.
1. Builds the row: `EventId`, `Type` (`EventTypeNames.Of(typeof(T))`), `TenantId` (the event's, else `ITenantContext`), `UserId` (the event's, else `ICurrentUser`), `CorrelationId` (`ICorrelationContext`), `TraceParent` (`Activity.Current?.Id`), `OccurredAt`, the record (from `IEntityEvent`: type `Issue`, id, label `WEB-12`), `Content` (JSON, web defaults), and one delivery per registered durable listener of `T` (`Listener` = `EventTypeNames.Of(handlerType)`). No durable listener: the event is Delivered at once (kept for the Events page, R4.4).
2. Inside an `OutboxScope`: adds the row to that store (same context, same transaction) and queues the immediate listeners for after the commit. Outside: saves the row in the default store at once, then runs the immediate listeners.
3. Immediate listeners run as `InProcessEventBus` runs them (spans, a failure logged and dropped).
4. After a row is saved (or the scope commits), signals the dispatcher to wake.

Running immediate listeners after the commit is a change from today for publishes inside a transaction (auth's flows): a cache is cleared once the change is visible, not before. The full suites check nothing depends on the old order (gap analysis).

**`BaseService.SaveAndPublishAsync`:**

```csharp
protected Task<OperationResult<T>> SaveAndPublishAsync<T>(
    IUnitOfWork unitOfWork,
    Func<CancellationToken, Task<OperationResult<T>>> save,
    Func<T, IEvent?> eventFor,
    CancellationToken ct = default);
```

Runs `save` and, when it succeeds, publishes `eventFor(result.Data)` in one transaction; a failed result rolls the transaction back (a new `IUnitOfWork` overload returns the operation's `OperationResult<T>` and rolls back when it failed). The result is the repository's. If the event row cannot be written, the transaction is rolled back and the operation fails with 500: a change is never kept without its event. (Today a failed publish never fails the operation; with the helper it does, because the event is part of the change. Publishes outside the helper keep today's rule.)

**Project Tracker:** `ProjectTrackerDbContext`'s unit of work is `DbContextUnitOfWork<ProjectTrackerDbContext>`, injected into `IssueService` (an app project may use its own context's types). Create, update and delete use `SaveAndPublishAsync`.

## 4. The tables (R7)

`{Module}OutboxEvents`: `Id` (the event id, primary key), `Type`, `TenantId?`, `UserId?`, `CorrelationId?`, `TraceParent?`, `OccurredAt`, `RecordType?`, `RecordId?`, `RecordLabel?`, `Content` (jsonb), `Status` (Waiting, Delivered, Failed), `CompletedAt?`. Indexes: (`Status`, `OccurredAt`), (`TenantId`, `OccurredAt`), (`CorrelationId`).

`{Module}OutboxDeliveries`: `Id`, `EventId` (cascade), `Listener`, `Status` (Waiting, Delivered, Failed, Dismissed), `Attempts`, `NextAttemptAt`, `LockedUntil?`, `LastError?` (the exception type and message, 2,000 characters at most; no stack trace), `DeliveredAt?`. Unique (`EventId`, `Listener`). Index (`Status`, `NextAttemptAt`).

Not tenant entities: the worker reads every tenant's rows; the events API filters by tenant itself (§6).

## 5. The worker (R3, R4)

`OutboxDispatcher : BackgroundService`, one per app, reading every registered store in turn:

1. **Wait** for the poll interval or the wake signal. Paused (`IOutboxControl.Paused`, §7): take nothing.
2. **Claim** in a short transaction: up to `BatchSize` deliveries that are Waiting with `NextAttemptAt <= now` and not locked (`LockedUntil` null or past), `FOR UPDATE SKIP LOCKED`, setting `LockedUntil = now + Lease`. Two copies of the app take different rows (R4.2); a copy that stopped mid-delivery leaves the lock to expire, and the delivery is taken again (R4.7).
3. **Deliver** each, in a new DI scope:
   - `TenantContext.TenantId` = the event's tenant; `AmbientIdentity` = the event's user (`JwtCurrentUser` reads it when there is no HTTP request); `CorrelationContext.Begin(event's correlation ID)`.
   - `BackgroundRun.Start("deliver {Type} to {Listener}")` with a span linked to the stored `TraceParent` (R4.5).
   - The event type and the listener are looked up among the **registered** durable listeners only (`EventTypeNames` of each registration); a row naming any other type is Failed with "unknown event type", never loaded by name (no type from the database is instantiated).
   - Each `IOutboxDeliveryFilter` runs first (the Dev tools fault, §7), then `HandleAsync`.
4. **Record:** success: Delivered, `DeliveredAt`, the lock cleared. Failure: `Attempts + 1`, `LastError`, `NextAttemptAt = now + min(5 s × 2^(attempts−1), 1 h)` with ±20% jitter; at `MaxAttempts`, Failed. Then the event: Delivered when all its deliveries are Delivered or Dismissed, Failed when one is Failed, else Waiting.
5. **Retention**, once an hour: delete Delivered events with `CompletedAt` older than `Retention` (their deliveries cascade). Failed events stay (R4.6).

A delivery's exception never stops the loop; a store that cannot be reached is logged and tried on the next round.

## 6. Changed fields (R6)

```csharp
public sealed record FieldChange(string Field, JsonElement? OldValue, JsonElement? NewValue);

public record EntityUpdatedEvent<T> : BaseEvent, IEntityEvent
{
    public required T Entity { get; init; }
    public IReadOnlyList<FieldChange> Changes { get; init; } = [];
}

var changes = EntityChanges.Between(before, after, ignore: ["description"]);
```

`EntityChanges.Between` serializes both DTOs with the web defaults (camelCase) and compares each top-level property's JSON; a nested object or list that differs is one change with the whole old and new value. `createdAt`, `createdBy`, `updatedAt` and `updatedBy` are always left out. `IssueService.UpdateAsync` passes the issue before (`current`) and after (the repository's result); nothing left out (the description is included, R6.4).

`IEntityEvent`: `RecordType` (the DTO's name without `Dto`), `RecordId` (the DTO's `Id`, or `EntityId` on delete), `RecordLabel` (set by the publisher; `IssueService` sets the key).

## 7. Reading events, and the Dev tools (R8, R9)

**`EventsService`** (Services) over all stores (`IEnumerable<IOutboxStore>`):
- `ListAsync(FilterParams)`: fields `type`, `status`, `recordType`, `recordLabel` (contains), `occurredAt` (range), `correlationId`, `userId`; newest first. Each store returns its first `page × size` rows and its count for the filter; the service merges them by `OccurredAt` and takes the page (bounded by the 100-per-page cap; fine for an admin page).
- `GetAsync(id)`: the event, its content and its deliveries.
- `RetryAsync(eventId, deliveryId)`: a Failed delivery back to Waiting with `Attempts = 0`, now; `DismissAsync`: Dismissed.
- **Who:** `IEventsAuthorizer.ScopeAsync(key)` returns All, one tenant, or none. `EventsAuthorizer` (auth): `events.read` / `events.retry` at the system scope: All; at an organization: that tenant's events (`TenantId`); else none (an empty list; 403 on retry and dismiss). Without the auth module, `AllowAllEventsAuthorizer`. The keys go to the built-in Tenant Admin and System Admin roles.

**`EventsController`:** `GET /api/events`, `GET /api/events/{id}`, `POST /api/events/{id}/deliveries/{deliveryId}/retry`, `POST /api/events/{id}/deliveries/{deliveryId}/dismiss`; pagination headers.

**Dev tools (125B, Project Tracker, Development only):**
- `IOutboxControl` (framework, singleton): `Paused`. `POST /api/dev/events/pause`, `/resume`, `GET /api/dev/events` (paused, and the faults).
- `DevListenerFaults : IOutboxDeliveryFilter`: `POST /api/dev/events/faults { listener, count }`; the next `count` deliveries to that listener throw "Failed on purpose (Dev tools)".
- **The assignment notice** (R9.3): `IssueAssignedNotice : IDurableEventHandler<EntityCreatedEvent<IssueDto>>, IDurableEventHandler<EntityUpdatedEvent<IssueDto>>`, registered with the dev mailbox. When the issue gets an assignee (created with one, or `assigneeId` in the changes), it puts "WEB-12 was assigned to you" in the dev mailbox for that person; a message for the same event id is not added twice (idempotent).

**The web app (125B):**
- **Events** in the organization's admin area (`/{org}/admin/events`), on `ListTable`: When, Type, Record (`WEB-12`), Who, Status, Attempts; filters Type, Status, Record, When. A row opens the event beside the list (as issues): its content, each listener with its status, attempts, last error, and Retry and Dismiss for a Failed one.
- In Development, a **Dev tools** panel on the page: Pause / Resume delivery, and "Make a listener fail the next N times" (the listener, N).
- TESTING.md **Part 18: Events** and `e2e/events.spec.ts`: an assignment shows a Delivered event and the mail arrives; paused, the event is Waiting and no mail, then on Resume one mail; with two faults, two failed attempts then Delivered and one mail.

## 8. Tests (R10)

- **Unit** (`GroundUp.Tests.Unit`): `EntityChanges` (changed, unchanged, nested, the audit fields left out, the ignore list); the retry waits and jitter bounds; `OutboxEventBus` (inside a scope: row added, immediate listeners after the commit, none on rollback; outside: saved then run); `InProcessEventBus` runs durable listeners when the outbox is off; the dispatcher with a substitute store (claims, records success and failure, Failed at the limit, unknown types, the filters, paused); `EventsService` merging two stores and the authorizer's three answers.
- **Integration** (`GroundUp.Tests.Integration`, Testcontainers, a test app with the outbox on and small intervals): a rolled-back change leaves no event; an event saved while the dispatcher is stopped is delivered once when it starts; two dispatchers deliver once; a failing listener is retried, Failed after the limit, delivered on Retry; a succeeded listener is not called again when another is retried; the tenant, user and correlation ID reach the listener; retention deletes old Delivered events only; the endpoints' permissions (organization admin: own tenant only; another organization's events never listed; system admin: all).
- **Project Tracker integration:** create, update and delete each write one event to `ProjectTrackerOutboxEvents` with the record `WEB-n`; the update's changes (priority old and new); an issue change and its event are in one transaction (a forced failure after the save leaves neither).
- **e2e and TESTING.md** (125B).

## 9. The PRs

1. **125A-1 the outbox:** Events (durable listeners, the outbox bus, the scope, the dispatcher, the store interface), Data.Postgres (mapping, store, unit of work), auth's mapping and migration, the app migration in Project Tracker, unit and integration tests.
2. **125A-2 using it:** changed fields; `SaveAndPublishAsync`; Project Tracker on the outbox; the events API, the authorizer and the keys; tests.
3. **125B the sample:** the assignment notice, Dev tools, the Events page, TESTING.md Part 18, e2e; BUILD_PHASES.md.

## 10. Gap analysis (after approval, 2026-12-21)

Fixes applied to the design above by these points; each is a task.

1. **Writing the row never saves anything else.** Adding the row to the context and calling `SaveChanges` would also save any other change the service has tracked but not saved. The store writes the event and its deliveries with an `INSERT` through the context's connection and transaction (provider SQL in `PostgresOutboxStore`), never through the change tracker. Outside a transaction it writes in a scope of its own.
2. **The mapping is applied in code, not discovered.** `GroundUpDbContext` discovers its configurations from its assembly; the outbox needs the context's module name, so `GroundUpDbContext.OnModelCreating` calls `OutboxModel.Apply(modelBuilder, OutboxModule)` itself. `AuthDbContext` overrides `OnModelCreating` without the base's configurations, so it calls it too, with `Auth`.
3. **Every context built on `GroundUpDbContext` gets the tables:** Project Tracker's migration, the test host's (`tests/GroundUp.Tests.Host`, `HostOutboxEvents`), auth's migration. Test contexts created with `EnsureCreated` get them without a migration.
4. **The worker starts after the migrations.** It waits for `IHostApplicationLifetime.ApplicationStarted`, so it never reads a table the startup migration has not made yet.
5. **Tests never sleep.** `IOutboxDispatcher.DeliverDueAsync()` runs one round (claim, deliver, record) and returns what it did; integration tests call it instead of waiting for the loop, and an option turns the loop off in test hosts (`RunInBackground = false`). Time comes from `TimeProvider`, so tests move the clock for retries and retention.
6. **Stopping cleanly.** A delivery cancelled because the app is stopping is not counted as an attempt: its lock is cleared so another copy takes it at once.
7. **A listener that no longer exists** (renamed or removed with deliveries waiting): the delivery is Failed with "unknown listener"; Dismiss clears it. A listener added later is not given old events (documented).
8. **Order is not guaranteed** between events of the same record when one is retried; listeners that care (Audit's History) order by `OccurredAt` (documented on `IDurableEventHandler<T>`).
9. **Personal data in stored events.** With `All`, auth's events are stored too (an invitation's email, a member's name). Only holders of `events.read` see them, who already see members; logs never include the content. Documented next to `OutboxStoring.All`.
10. **Events without a tenant** (system events) are shown only to a system admin.
11. **Filtering the stores.** The outbox rows are not `BaseEntity`; the store applies `FilterParams` with the framework's `ExpressionHelper` and a field map of its own, so the Events list filters and sorts like every list.
