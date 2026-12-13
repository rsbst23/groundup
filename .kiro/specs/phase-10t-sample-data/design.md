# Design: Sample Data Pages and Field Errors (GU-92)

## 1. Overview

Two parts. **92a** gives GroundUp field errors (`FieldErrors` on `OperationResult`, filled wherever GroundUp validates) and makes the sample's Customers, Orders and TodoItems tenant-scoped, with validators. **92b and 92c** add the web app's data pages: one generic list, detail and form per resource, driven by a field list, with the whole view in the address.

## 2. Field errors (92a)

### 2.1 Types (GroundUp.Core)

```csharp
namespace GroundUp.Core.Results;

/// One validation failure tied to a request field (GU-92).
public sealed record FieldError(string Field, string Message, string? Code);
```

`OperationResult` and `OperationResult<T>` gain `public IReadOnlyList<FieldError>? FieldErrors { get; init; }`. The JSON has `fieldErrors` (camelCase, as every other property; null when there are none).

New factories on both result types:

| Factory | Result |
|---|---|
| `ValidationFailed(IReadOnlyList<FieldError> fieldErrors, string message = "Validation failed")` | 400 `VALIDATION_FAILED`, `Errors` = the messages, `FieldErrors` = the list |
| `FieldFailure(string field, string message, string? code = null, int statusCode = 400)` | one field error; `ErrorCode` `VALIDATION_FAILED` for 400 |
| `AsFailure<TOther>()` (instance, on a failed result; both types; also to and from the non-generic one) | a failed `OperationResult<TOther>` with the same status, code, message, errors and field errors |

`AsFailure` on a successful result throws `InvalidOperationException` (a programming error, not a business outcome).

### 2.2 From FluentValidation (GroundUp.Services)

Core does not reference FluentValidation, so the conversion lives in `GroundUp.Services`:

```csharp
public static class ValidationResultExtensions
{
    /// The failures as field errors: the property path in camelCase per segment, the error code.
    public static IReadOnlyList<FieldError> ToFieldErrors(this ValidationResult result);

    /// 400 VALIDATION_FAILED with the messages and the field errors.
    public static OperationResult<T> ToFailure<T>(this ValidationResult result, string? message = null);
    public static OperationResult ToFailure(this ValidationResult result, string? message = null);
}
```

- **Path**: FluentValidation's `PropertyName` (`Options[0].Value`, `Email`, an `OverridePropertyName`) with the first letter of each dot segment lowered: `options[0].value`, `email`. A rule on the whole object (empty name) gives `""`.
- **Code**: `ValidationFailure.ErrorCode` (`NotEmptyValidator`, ... ; FluentValidation 11 names its built-in codes after the validator, for example `NotEmptyValidator`); a `WithErrorCode("...")` wins. The codes are passed through as they are.
- **Message**: `message` when given, otherwise "Validation failed". The auth and settings services that today put the first failure's message in `Message` pass it (`result.Errors[0].ErrorMessage`), so their messages do not change (requirement 1.6).

### 2.3 Where it is used

- `BaseService.ValidateAsync` returns `validationResult.ToFailure<TDto>()`.
- The six services that run FluentValidation validators themselves (`AuthFlowStateService`, `InvitationService`, `JoinLinkService`, `OrganizationProvisioningService`, `PolicyService`, `RoleService`; nine places) replace their `BadRequest(..., Errors.Select(...))` with `ToFailure`. The flow handlers' `ValidateAsync` is the ID token check and `SettingsService`'s is `ISettingWriteValidator` (G8), not FluentValidation: unchanged.
- Some copies leave `Errors` out on purpose or by accident (`Fail(x.Message, x.StatusCode, x.ErrorCode)`); with `AsFailure` they carry them. Each such place is checked in the commit: the errors are the same user-facing messages the inner call already returns elsewhere, so passing them on is the intended behaviour; a place where they must not travel keeps its explicit `Fail`.
- Every hand-written copy of a failure into another result type (`Fail(x.Message, x.StatusCode, x.ErrorCode, x.Errors)`, 98 places in 16 files, plus `BadRequest(x.Message, x.Errors)` in `OrderService`) becomes `x.AsFailure<T>()`, so no layer drops field errors. A mechanical change, one commit.
- `ExceptionHandlingMiddleware` is unchanged: exceptions do not carry field errors (no `ValidationException` is added).

### 2.4 The web client

`ApiError` gains `fieldErrors: FieldError[]` (from `fieldErrors` in the body; empty otherwise). `ErrorPanel` lists them as "field: message" when the form did not place them (an error with no matching field, or a panel outside a form). A form helper `fieldErrorsFor(error, fields)` maps them to the form's fields and returns the rest.

## 3. Tenant-scoped sample data (92a)

- `Customer`, `Order`, `TodoItem` implement `ITenantEntity` (`TenantId`). `CustomerRepository` and `TodoItemRepository` derive from `BaseTenantRepository` (constructor takes `ITenantContext`), as `WorkspaceRepository` does.
- `OrderRepository` reads and writes through its own methods (detail with the customer, create from `CreateOrderDto`, update from `UpdateOrderDto`). It derives from `BaseTenantRepository` for the list and delete, and its own methods filter by `TenantId` and set it on create (with the same "no organization: 403 `TENANT_REQUIRED`" rule; the check is a protected helper of `BaseTenantRepository` reused here).
- **Order's customer**: `OrderService.CreateAsync` asks `CustomerRepository.GetByIdAsync(dto.CustomerId)` (tenant-filtered); a 404 becomes `FieldFailure("customerId", "The customer is not in this organization.", "CustomerNotFound")`. `UpdateOrderDto` has no customer, so only create checks.
- **Migration** `TenantScopedSampleData` (sample's own migrations): deletes Orders, Customers and TodoItems (in that order), adds `TenantId uuid not null` and an index on `(TenantId)` to each. No foreign key to the auth tables (modules do not reference each other's tables; Workspace does the same).
- **Model**: `TenantId` required and indexed for the three entities in `SampleDbContext.OnModelCreating`, where the sample configures its entities today (as `Workspace`); moving them to `IEntityTypeConfiguration` classes is not part of this story.
- **Deleting a customer with orders**: the foreign key is `Restrict` and nothing catches the failure today. A `CustomerService.DeleteAsync` override asks `OrderRepository` whether the customer has orders (one `Any` query, tenant-filtered) and answers 409 `CONFLICT` "The customer has orders; delete them first." before deleting.
- **Soft delete** is unchanged (the interceptor and the global filter); with the tenant filter, a list is "this organization, not deleted".

## 4. Sample validators (92a)

In `GroundUp.Sample` (`Validators/`), registered with `AddValidatorsFromAssemblyContaining`:

| Validator | Rules |
|---|---|
| `CustomerDtoValidator` | Name required, max 200; Email required, valid email, max 200; Phone max 50 |
| `TodoItemDtoValidator` | Title required, max 200; Description max 1000 |
| `CreateOrderDtoValidator` | CustomerId not empty; Total ≥ 0; ItemCount ≥ 0; DiscountPercent 0 to 100; ShippingWeight ≥ 0 when given; TrackingNumber max 100; ShipDate not before OrderDate when given; Priority a defined value |
| `UpdateOrderDtoValidator` | the same for its fields; Status one of `OrderStatuses.All` (Pending, Processing, Shipped, Delivered, Cancelled; a new static class, as `Status` is a string column) |
| `WorkspaceDtoValidator` | Name required, max 200; Description max 1000 |

The maxima are the column lengths in `SampleDbContext`; one test per rule with its field and code.

## 5. Filters over HTTP (92a check)

Checked in 92a-2: the repeated form binds as it is (`SampleDataApiTests`); no binder was needed. The web app sends `Filters[f]`, `ContainsFilters[f]`, `MinFilters[f]`, `MaxFilters[f]` and `MultiValueFilters[f]` repeated (`MultiValueFilters[Priority]=High&MultiValueFilters[Priority]=Low`). No HTTP test covers the multi-value form today: 92a adds one for each kind on `/api/orders`; if the repeated form does not bind to `Dictionary<string, List<string>>`, 92a fixes the binding (a small model binder in GroundUp.Api) rather than inventing another format in the web app.

## 6. Web app (92b, 92c)

### 6.1 Routes

| Route | Page |
|---|---|
| `/s/$scope/data` | the resources (Customers, Orders, Todo items, Workspaces) with what each shows (tenant-scoped, audited, soft-deleted) |
| `/s/$scope/data/$resource` | the list (`resource` one of `customers`, `orders`, `todo-items`, `workspaces`; anything else: not found) |
| `/s/$scope/data/$resource/$id` | the detail, with Edit and Delete |

Create and edit are dialogs on the list and detail pages. A System tab shows "Open an organization to see its data" (with CHANGE) on all three instead of calling the API.

### 6.2 Field lists

`features/data/resources.ts` describes each resource:

```ts
interface FieldSpec {
  key: string;              // the DTO property (camelCase)
  label: string;
  type: 'text' | 'email' | 'number' | 'integer' | 'bool' | 'date' | 'datetime' | 'enum' | 'reference';
  options?: { value: string; label: string }[];   // enum
  reference?: { resource: 'customers'; label: (row) => string };  // Order's customer
  list?: boolean;           // a column in the table (from the list DTO)
  sortable?: boolean;
  filter?: 'contains' | 'exact' | 'range' | 'bool' | 'multi';
  form?: 'create' | 'both'; // in the create form only (Order's customer, OrderDate), or create and edit
  readOnly?: boolean;       // shown in the detail only (OrderNumber, Status on create)
}
interface ResourceSpec {
  key: 'customers' | 'orders' | 'todo-items' | 'workspaces';
  path: string;             // /api/customers ...
  label: string;            // "Customers"
  singular: string;
  fields: FieldSpec[];
  auditable: boolean;
  softDelete: boolean;
  canCreate: boolean;       // false for workspaces (the scope picker creates them)
  deleteNote?: string;      // shown in the delete dialog
}
```

The order DTOs carry `priority` as a name (`Low`, `Normal`, `High`, `Critical`; the validators check it against `OrderPriority`), and a multi-value filter sends the names (the API's `Enum.Parse` takes them, ignoring case). `status` is a string with the five values of `OrderStatuses`. The types match the API's DTOs: Orders' list (`OrderListDto`, with `customerName`), detail (`OrderDetailDto`, with the customer and audit fields), create and update DTOs.

### 6.3 Address state

`dataSearchSchema`: `page`, `pageSize` (10, 25, 50, 100, 200; default 25), `sort` (a field `asc|desc`), `q`, and `f` = the filters as an object keyed by field: `f[name]=abc`, `f[total.min]=10`, `f[total.max]=99`, `f[priority]=High,Low`, `f[isUrgent]=true`. Unknown fields and values that do not parse are dropped. `toQuery(resource, view)` turns the view into the API's `FilterParams` query (section 5), with only the fields the resource lists as filterable. Typing (search, filter text) replaces the history entry; paging, sorting, page size and filter choices push one.

### 6.4 List page

- Above the table: "Data of {organization}" (the tab's scope; a workspace tab names its organization and says the data belongs to it), the resource's note, **New** (when `canCreate`).
- Filters row from the field list: text box (contains or exact), min and max boxes (number, date), a three-way Bool select, a multi-select for enums, a customer picker (orders).
- The table: the list fields, sortable where allowed, a row links to its detail. Paging with the page size select.
- Next to the paging: `X-Total-Count 42 · X-Page-Number 2 · X-Page-Size 25 · X-Total-Pages 2`, as received. When `X-Page-Size` is smaller than the asked size: "100 per page (the API's maximum)".
- `usePageBack` as the other lists.

### 6.5 Detail and form

- Detail: every detail field with its label; for auditable resources a "Created … by …, updated … by …" block; Edit, Delete.
- Form (dialog): the create or update fields; inputs by type (text, number, Bool switch, date and date-time as in the settings editors, enum select, customer picker). On 400, field errors go under their fields (`fieldErrorsFor`); anything left, and every other refusal, in ErrorPanel at the top of the dialog.
- Delete dialog: the resource's `deleteNote` ("Kept but hidden (soft delete)" for todo items; "Its members and roles go too" for workspaces).

### 6.6 Queries

Under a `['data', resource]` key: list (with `keepPreviousData`), detail, and the customer picker (a page of customers searched by name). A write invalidates the resource; an order write also invalidates customers (none today, harmless) and the reverse is not needed.

## 7. Tests

- **Unit (92a)**: `ToFieldErrors` (paths, nested and indexed, object-level rule, `WithErrorCode`), `ToFailure` messages, `AsFailure` between all result types and on success (throws), `BaseService` validation; every sample validator rule (field and code).
- **Integration (92a)**: a 400 with `fieldErrors` over HTTP from a sample endpoint and from an auth endpoint (create role with an empty name); tenant isolation for customers, orders and todo items (A creates, B lists, gets, updates, deletes: none or 404); an order with B's customer: 400 on `customerId`; System: 403 `TENANT_REQUIRED`; TodoItem soft delete (row kept, hidden); `PageSize=200` gives `X-Page-Size: 100`; each filter kind over HTTP (section 5). The existing TodoItem CRUD, filter, paging and sorting tests, and `CorrelationIdTests` (which call `/api/todoitems`), move to a signed-in organization (the test token of `TenantIsolationTests`). A customer with orders cannot be deleted (409).
- **Web (92b, 92c)**: `toQuery` per filter kind, the search schema, `fieldErrorsFor`, the cap message, `ApiError.fieldErrors`.
- **Playwright (92c)**, TESTING.md Part 10: Alice creates two customers and an order, sees a field error (an invalid email) under the field, filters (contains, range, several priorities), sorts and pages; opens the address in a second tab and sees the same view; asks 200 per page and sees the cap; deletes a todo item; Bob, in his own organization, sees none of Alice's data; a System tab says to open an organization.

## 8. Docs

ARCHITECTURE.md: field errors (shape, `ToFailure`, `FieldFailure`, `AsFailure`, how an application's forms use them). The API guide: the error response with `fieldErrors`. TESTING.md Part 10 and the e2e README. BUILD_PHASES.md (Phase 10t4).

## 9. PRs

| PR | Contents |
|---|---|
| 92a-1 | Field errors: Core types and factories, the Services helper, `BaseService`, the services that validate themselves, the `AsFailure` conversions, web `ApiError` and `ErrorPanel`, tests, ARCHITECTURE and API guide |
| 92a-2 | Tenant-scoped sample data, the migration, sample validators, the order's customer check, the filter binding check, integration tests |
| 92b | Mockups; the data pages with Customers and Todo items |
| 92c | Orders and Workspaces, TESTING.md Part 10, Playwright |

## 10. Notes for review

- **92a split in two** (requirements D11 had one 92a): field errors touch about 30 framework files on their own, so the sample changes get their own PR.
- **All 98 failure copies converted** to `AsFailure`, not only the validation paths, so a field error cannot be dropped by a layer that was not expected to see one. Mechanical, in its own commit.
- **Codes are FluentValidation's names** (`NotEmptyValidator`, `EmailValidator`, ...), passed through. Mapping them to shorter names (`NotEmpty`) would be a GroundUp convention to keep up with FluentValidation; passing them through costs nothing and a validator can always set its own with `WithErrorCode`.
- **No `ValidationException`**: unchanged (agreed).

## 11. Gap analysis (before tasks)

| # | Gap | Resolution |
|---|---|---|
| G1 | Deleting a customer with orders fails on the `Restrict` foreign key with nothing catching it | `CustomerService.DeleteAsync` checks first: 409 `CONFLICT` (section 3) |
| G2 | `Order.Status` is a free string | `OrderStatuses` with five values; the update validator and the web's options use it (sections 4, 6.2) |
| G3 | Validator maxima did not match the columns (Email 200, Description 1000) | Corrected (section 4) |
| G4 | How enums travel | The order DTOs carry `priority` as a name, not a number; the web's options and multi-value filters use the names (section 6.2) |
| G5 | `CorrelationIdTests` call `/api/todoitems` without an organization | Moved to a signed-in organization (section 7) |
| G6 | Some failure copies left `Errors` out | Checked one by one in the `AsFailure` commit (section 2.3) |
| G7 | The sample configures entities in `SampleDbContext`, not configuration classes | `TenantId` goes there; no refactor (section 3) |
| G8 | Settings value checks (type, range, `ISettingWriteValidator`) return messages without a field | Unchanged in this story: the settings editor shows them in its row; a `value` field error can come later |
