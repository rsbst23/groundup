# Object-level security (GU-40)

GroundUp's permissions answer "may this person read issues in this project?". Object-level security answers "which
of the project's issues?". An application names **containers** (Project Tracker's areas, Discover's levels) and the
**secured records** inside them. A **grant** gives a role a policy on a container: the role's members may do to the
records of that container, and of the containers inside it, what the policy allows. A grant only narrows: nobody
gets more than their roles allow in the scope.

## Setup

```csharp
builder.Services.AddGroundUpSecurity(security => security
    .Container<Area>(c => c
        .Parent(a => a.ParentId)
        .Scope(a => a.ProjectId, ProjectScopeHierarchy.Key)
        .Named(() => "area", () => "areas"))
    .Secure<Issue>(s => s
        .Scope(i => i.ProjectId, ProjectScopeHierarchy.Key)
        .AccessKey(i => i.AreaId)
        .InContainer<Area>()
        .Permissions(read, create, update, delete)
        .Mode(AccessMode.Explicit)
        .Recompute(RecomputeMode.Immediate)));
builder.Services.AddGroundUpSecurityPostgres<ProjectTrackerDbContext>();
```

- In the context's `OnModelCreating`: `SecurityModel.Apply(modelBuilder, OutboxModule)` adds `{Module}AccessGrants`,
  `{Module}EffectiveGrants` and `{Module}AccessRecomputes`, beside the records (one set per context, so a database
  per case keeps its own grants). Add a migration.
- The record's repository derives from `BaseSecuredRepository<TEntity, TDto>`. Every read, count, update and delete
  is filtered in the database query; a record the person may not read is not found.
- `GroundUp.Security.Api` adds `/api/access-grants` (list, grant, revoke, pending, apply). The permissions are
  `security.grants.read`, `create`, `delete` and `apply`, checked at the container's scope.

## Rules

- **Inheritance:** a grant on a container covers the containers inside it. A grant lower down adds to it.
- **Deny wins:** a policy's Deny on a permission wins over every Allow, across the person's roles and down the tree.
- **No admin bypass:** built-in admins hold the feature permissions, but see a restricted container only through a
  grant to one of their roles.
- **Modes**, per secured type, changeable per scope through the settings `security.{type}.mode`:
  - **Off:** containers do not limit anything.
  - **Implied:** a container is visible to everyone who holds the feature permission, unless a grant denies it.
  - **Explicit:** a container is visible only through a grant. Records without a container stay visible, unless
    the type is set up with `HideRecordsWithoutKey()`.
- **Recompute**, per scope through `security.{type}.recompute`: **Immediate** (a grant change counts at once) or
  **Deferred** (it waits for Apply, which runs in the background). Moving, adding and deleting containers always
  count at once.
- **Single-record grants:** `.RecordGrants()` instead of `.InContainer<T>()`; the access key is the record's own id
  while it is restricted.
- **Background work** runs as the person whose change raised the event. Work that must see everything asks for it
  with `IRecordAccessScope.AsSystem(reason)` (code only, logged); `AsUser(userId)` runs a block as another person.
- **Another person:** `BaseSecuredRepository.PeopleAllowedAsync` answers who may read a record at a place (for
  example, whether an assignee could see the issue); `AccessKeysAllowedAsync` lists the containers the current
  person may put records in.
- The Audit log and the Events page leave out the entries of records the reader may not read.

## Large secured lists

Measured with 10 million records in one scope (the performance test, `perf/GroundUp.Security.Performance`; the
results are in the design, P1 to P8):

- **Counts (P3).** An exact count of millions of rows is slow whether or not the records are secured (326 ms at 10
  million with no security). Counts are exact today. For a secured type with more than about a million records per
  scope, plan for the capped count (GU-156) or show "more than N" in the app.
- **Sorting (P4).** Sorting on a column without an index is slow at this size anyway (811 ms with no security, about
  3 s with single-record grants). Give every sortable column of a large secured list an index that starts with the
  scope column, for example `(ProjectId, UpdatedAt)`. Free-text search over such lists belongs in a search engine.
- **Lists across scopes** use the list of visible containers first (Two-step); a page in one scope is about 10 ms.
- **Recompute** of a whole tree of 50,000 containers takes under 3 s; an Immediate grant on a top container of
  50,000 takes under a second.
