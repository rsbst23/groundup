# Tasks: Sample Data Pages and Field Errors (GU-92)

Requirements: [requirements.md](requirements.md). Design: [design.md](design.md). One task group at a time; build, test and commit after each, then stop for review.

## PR 92a-1: Field errors

- [x] 1. Field errors in Core and Services
  - [x] 1.1 `FieldError`; `FieldErrors` on both result types; `ValidationFailed`, `FieldFailure`, `AsFailure` (design §2.1)
  - [x] 1.2 `ValidationResultExtensions` (`ToFieldErrors`, `ToFailure`) in `GroundUp.Services` (§2.2); `BaseService.ValidateAsync` uses it
  - [x] 1.3 The services that run FluentValidation themselves (six classes, nine places) use `ToFailure`, keeping their messages (§2.3)
  - [x] 1.4 Unit tests (§7, 92a: paths, codes, object-level rule, messages, `AsFailure` between all types and on success, `BaseService`); integration test: a 400 with `fieldErrors` from an auth endpoint; all suites; commit
  - _Requirements: 1.1 to 1.4, 1.6, 1.7_

- [x] 2. No layer drops field errors; the web client
  - [x] 2.1 The hand-written failure copies become `AsFailure` (98 places in 16 files, and `OrderService`); each place that left `Errors` out checked (§2.3, G6)
  - [x] 2.2 Web: `ApiError.fieldErrors`, `fieldErrorsFor`, `ErrorPanel` lists unplaced field errors (§2.4); web tests
  - [x] 2.3 ARCHITECTURE.md (field errors) and the API guide's error section; all suites; commit; PR info
  - _Requirements: 1.5, 5.5_

## PR 92a-2: Tenant-scoped sample data

- [ ] 3. Tenant scoping, validators and filters over HTTP
  - [ ] 3.1 `ITenantEntity` on `Customer`, `Order`, `TodoItem`; repositories on `BaseTenantRepository`; `OrderRepository`'s own methods filter and set the organization; `SampleDbContext`; migration `TenantScopedSampleData` (§3)
  - [ ] 3.2 Order's customer check (`FieldFailure` on `customerId`); `CustomerService.DeleteAsync` refuses a customer with orders (409, G1); `OrderStatuses` (G2)
  - [ ] 3.3 Sample validators (§4), registered; unit tests per rule
  - [ ] 3.4 Integration tests: isolation for the three entities, the other organization's customer, System 403, soft delete kept and hidden, 409 on a customer with orders, `PageSize=200` gives `X-Page-Size: 100`, each filter kind over HTTP including `MultiValueFilters` (fix the binding if needed, §5), a 400 with `fieldErrors` from a sample endpoint; existing TodoItem and correlation ID tests in a signed-in organization (G5); all suites; commit; PR info
  - _Requirements: 2, 3, 5.1, 5.2_

## PR 92b: Data pages

- [ ] 4. Mockups
  - [ ] 4.1 `mockups/`: the resource list, a list with filters and the headers, the detail, the form with a field error; commit; stop for review

- [ ] 5. The generic pages with Customers and Todo items
  - [ ] 5.1 `features/data/resources.ts` (field lists, §6.2) for customers and todo items; `api/data.ts` (list with headers, get, create, update, delete)
  - [ ] 5.2 The search schema and `toQuery` (§6.3); routes `/s/$scope/data`, `/data/$resource`, `/data/$resource/$id` (§6.1)
  - [ ] 5.3 List page (filters, table, paging, page size, headers, the cap message), detail, form dialog with field errors, delete dialog; the System tab message (§6.4, §6.5)
  - [ ] 5.4 Web tests (`toQuery` per filter kind, the schema, the cap message); a browser check; all suites; commit; PR info
  - _Requirements: 4.1 to 4.7, 4.9, 4.10, 5.3_

## PR 92c: Orders, Workspaces, TESTING.md

- [ ] 6. Orders and Workspaces
  - [ ] 6.1 Orders: list, detail, create and update DTOs, the customer picker, priority and status options (§6.2, G2, G4)
  - [ ] 6.2 Workspaces: list, detail, edit and delete, no create (requirement 4.8)
  - [ ] 6.3 TESTING.md Part 10 and `e2e/sample-data.spec.ts` (§7); the e2e README; BUILD_PHASES.md; all suites; commit; PR info
  - _Requirements: 4.6, 4.8, 5.4, 5.5_

## After GU-92

- Jira: GU-92 Done; BUILD_PHASES verification.
