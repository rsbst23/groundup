# Requirements: Sample Data Pages and Field Errors (GU-92)

## Context

GU-92 adds the test console's pages for the sample's own data, which exercise the base repository, service and controller features (GU-4, GU-6): CRUD, FilterParams filters, sorting, paging and the pagination headers. It also gives GroundUp validation errors that name their field, so an application's forms can show an error under the field without parsing messages. The story was written before GU-105 and GU-112 and is updated here.

What exists (checked against main after GU-91):
- **Entities.** `Customer`, `Order` and `TodoItem` are `IAuditable` and not tenant-scoped: every organization sees the same rows. `TodoItem` is also `ISoftDeletable`. `Workspace` is `ITenantEntity` (`BaseTenantRepository`), and its create and delete run the scope lifecycle (GU-105).
- **HTTP.** `/api/customers`, `/api/orders`, `/api/todoitems`, `/api/workspaces`: list (`FilterParams`), get, create, update, delete. Orders have separate list, detail, create and update DTOs; `IOrderService` requires `orders.create`, `orders.update` and `orders.delete`. Lists set `X-Total-Count`, `X-Page-Number`, `X-Page-Size` and `X-Total-Pages`.
- **Filters.** `FilterParams` from the query string: `Filters[f]` (exact), `ContainsFilters[f]`, `StartsWithFilters[f]`, `EndsWithFilters[f]`, `MinFilters[f]`, `MaxFilters[f]`, `MultiValueFilters[f]` (repeated), `SearchTerm`, `SortBy`, `PageNumber`, `PageSize`. `PageSize` is capped at 100 (`PaginationParams.DefaultMaxPageSize`). The sample repositories filter and sort by any entity property (`ExpressionHelper`).
- **Tenant context.** `ITenantContext.TenantId` is the request's organization (GU-112): in a workspace tab, the workspace's organization. With no organization (a System tab), `BaseTenantRepository` fails closed: 403 `TENANT_REQUIRED`.
- **Validation.** `BaseService.ValidateAsync` runs the DTO's FluentValidation validator and returns 400 "Validation failed" with `Errors` = the messages only; the field is lost. Six services in the auth module run FluentValidation validators themselves (nine places) and build the same kind of result. The sample has no validators. `OrderService` copies `Message` and `Errors` into its own result type.
- **Web.** `/s/{scope}/data` is a placeholder. `api/workspaces.ts` and the scope picker create workspaces. `ErrorPanel` shows the status, code, message, `errors` and the correlation ID.

## Decisions (with Rob)

| # | Decision |
|---|---|
| D1 | **Field errors** in GroundUp: `OperationResult` gains an optional `FieldErrors` list of `{ Field, Message, Code }` next to `Errors`, which stays (its messages are unchanged), so existing callers keep working. |
| D2 | `Field` is the property path as the request body names it (camelCase, `options[0].value`); `Code` is FluentValidation's error code (`NotEmpty`, `MaximumLength`, ...) or a custom code. |
| D3 | One helper in `GroundUp.Services` turns a FluentValidation result into the 400 result; `BaseService` and every GroundUp service that validates use it. A second helper makes a single field error from business logic. |
| D4 | `Customer`, `Order` and `TodoItem` become **tenant-scoped**; the migration deletes the existing rows (sample data, no organization). An order's customer must be in the same organization (400 on `customerId`). |
| D5 | The sample gets **validators** for its create and update DTOs. |
| D6 | A workspace tab shows its **organization's** data; a System tab shows "Open an organization to see its data" instead of the 403. |
| D7 | **Permissions** unchanged: Orders keep `orders.*`; Customers and TodoItems are open to anyone in the organization (more may come later). |
| D8 | **Soft delete** looks like any delete in the console; automated tests check that the row is kept and hidden; TESTING.md gives the SQL to see it. No "include deleted" endpoint. |
| D9 | **Page size** in the address with the rest of the view (page, sort, search, filters), so a link shows the same view. Choices 10, 25, 50, 100 and 200; above 100 the page shows the API's cap from `X-Page-Size`. |
| D10 | Generic pages driven by a **hand-written field list per resource** in the web app (label, type, filter kind, in the list, in the form). Not the future UI.Metadata module. |
| D11 | PRs: **92a** field errors, tenant scoping, sample validators; **92b** generic list, detail and form with Customers and TodoItems; **92c** Orders and Workspaces, TESTING.md Part 10, Playwright. Mockups first for the pages. |

## Requirements

### Requirement 1: Field errors (92a)

1. `OperationResult` and `OperationResult<T>` have `FieldErrors`: null, or a list of `FieldError(Field, Message, Code)` (a record in `GroundUp.Core`). The JSON response carries it as `fieldErrors`, omitted or null when there are none.
2. A validation failure gives 400 `VALIDATION_FAILED`, message "Validation failed", `Errors` = the messages (as today) and `FieldErrors` = one entry per failure.
3. `Field` is the failure's property path in camelCase per segment (`customerId`, `options[0].value`); a rule on the whole object has an empty field. `Code` is the failure's error code (FluentValidation's built-in codes, or the validator's `WithErrorCode`).
4. A helper creates a single field error result for business rules, for example `OperationResult<T>.FieldFailure("customerId", message, code)`; status 400 unless given.
5. Converting a failed result to another result type keeps `FieldErrors` (and the status, code, message and errors), so a service can pass on a repository's or validator's failure without losing them.
6. `BaseService.ValidateAsync` and the services in the auth and settings modules that run validators themselves use the helper of D3. Their responses change only by gaining `fieldErrors`.
7. Messages stay the validators' (resource strings where they already are); nothing new is matched on message text.

### Requirement 2: Tenant-scoped sample data (92a)

1. `Customer`, `Order` and `TodoItem` implement `ITenantEntity`; their repositories derive from `BaseTenantRepository`, so every read, update and delete is limited to the request's organization, and create sets it.
2. A migration adds `TenantId` (required, indexed) to the three tables and deletes the existing rows.
3. Creating or updating an order checks that its customer is visible in the organization; otherwise 400 with a field error on `customerId`.
4. With no organization (System), the endpoints answer 403 `TENANT_REQUIRED` (existing behaviour of `BaseTenantRepository`).
5. TodoItem's soft delete works as before within an organization: deleted items are hidden from lists and gets; the row is kept with `IsDeleted`, `DeletedAt`, `DeletedBy`.
6. The sample's integration tests for TodoItems (CRUD, filtering, paging, sorting) run in a signed-in test organization; a test shows that organization B does not see A's customers, orders and todo items.

### Requirement 3: Sample validators (92a)

1. Validators for `CustomerDto`, `TodoItemDto`, `CreateOrderDto`, `UpdateOrderDto` and `WorkspaceDto` (create and update), for example: name or title required with a maximum length, a valid email, totals and counts not negative, a discount between 0 and 100, a ship date not before the order date.
2. Each rule has a field and a code (Requirement 1), tested with one test per rule.

### Requirement 4: Generic data pages (92b, 92c)

1. `/s/{scope}/data` lists the resources (Customers, Orders, Todo items, Workspaces), with a note on what each shows: tenant-scoped, audited, soft-deleted.
2. `/s/{scope}/data/{resource}`: a table of the list DTO with sorting by column, a search box (`SearchTerm`), filters, paging and page size; above it, "Data of {organization}"; next to it, the four pagination headers as received.
3. **Filters** per field by kind: text (contains, or exact), number and date (min and max), Bool (yes, no, any), enum (several values, `MultiValueFilters`), reference (Order's customer, exact). The whole view (page, page size, sort, search, filters) is in the address; changing it replaces the entry for typing and adds one for paging.
4. **Page size** choices 10, 25, 50, 100, 200 (default 25). When the API's `X-Page-Size` is smaller than asked, the page says "100 per page (the API's maximum)".
5. **Detail** `/s/{scope}/data/{resource}/{id}`: every field of the detail DTO, the audit fields (created and updated, at and by) where the entity is auditable.
6. **Create and edit** in a form built from the field list (the create and update DTOs for Orders; a field not in the update DTO is read-only on edit). A 400 with field errors shows each under its field; other refusals (403 `PERMISSION_REQUIRED` for orders, 404) go through ErrorPanel.
7. **Delete** asks first; for todo items the dialog says the item is kept but hidden (soft delete).
8. **Workspaces**: list, detail, edit and delete on these pages; creating stays in the scope picker (it makes the creator the workspace's Admin). Delete says that the workspace's members and roles go too.
9. A System tab shows "Open an organization to see its data" with the scope picker; a workspace tab shows the organization's data.
10. The navigation's **Data** item opens the resource list.

### Requirement 5: Tests and docs

1. Unit tests: the field error helper (paths, codes, the object-level rule, conversion keeps them), `BaseService` validation, each sample validator rule.
2. Integration tests: a 400 with `fieldErrors` through HTTP (sample and an auth endpoint), tenant isolation for the three entities, the order's customer from another organization, TodoItem soft delete, the page size cap in `X-Page-Size`.
3. Web tests: the field lists to query strings (each filter kind), the address state, field errors mapped to form fields, the page size cap message.
4. Playwright, TESTING.md **Part 10**: Alice creates customers and an order in her organization, filters, sorts and pages them, sees a field error, deletes a todo item; Bob's organization shows none of it; a link with filters opens the same view in another tab; a page size of 200 shows the cap.
5. Docs: ARCHITECTURE.md (field errors: shape, helper, how an application uses them), the API guide's error section, BUILD_PHASES.md, the e2e README.
