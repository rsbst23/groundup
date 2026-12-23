# Video 13: Object-level security (pilot, GU-161)

About 3 minutes, 430 words of narration. **Narration** is read by the voice; **Screen** is what the recording shows;
**Caption** is the line drawn at the bottom of the screen (short, so it reads at a glance).

The world the recording creates first (not shown): an organization with the project **Shop**, its areas Frontend,
Backend › Payments, and Security › Vulnerabilities and Pen tests, an issue in each and one without an area. Roles:
Developer (the built-in Project Member) and Security team. Policies: Issue worker (read, create, update) and No update
(denies update). Grants: Developer has Issue worker on Frontend and Backend; Security team has Issue worker on Security
and No update on Pen tests. People: Ann, the organization's admin; Dana, a Developer; Sam, a Developer and in Security
team.

---

### Scene 1: Title (5 s)
**Screen:** title card: *GroundUp · Object-level security* / *Which records, not only which features*.
**Narration:** "GroundUp, object-level security."

### Scene 2: The problem (20 s)
**Screen:** a plain slide with two questions, the second one highlighted as it is read:
*May Dana read issues in this project?* / *Which issues may Dana read?*
**Narration:** "Permissions answer the first question: may this person read issues in this project? Most business
applications soon need the second one: which records? A security team's findings, a law firm's case files, a
department's personnel records. The feature is the same for everyone; the data is not."
**Caption:** Permissions decide the feature. Object-level security decides the records.

### Scene 3: Areas and grants (35 s)
**Screen:** Ann's browser, Project settings › Areas of Shop. The tree. Select **Backend**: the grant *Developer ·
Issue worker · This area* is highlighted. Select **Payments**: the same grant, *from Backend*, highlighted. Select
**Pen tests**: *Security team · Issue worker · from Security* and *Security team · No update · This area*.
**Narration:** "In Project Tracker, a project has areas. An area is a container: it could just as well be a folder, a
case, a region or a department. A grant gives a role a policy on a container. Developers have Issue worker on Backend,
and Payments, inside Backend, inherits it. The Security team has Issue worker on Security, and one more grant on Pen
tests: a policy that denies update. Grants use the roles and policies the organization already has. There is nothing
new to learn."
**Captions:** A grant: a role, a policy, a container. / Grants cover the containers inside. / A Deny lower down
narrows it.

### Scene 4: Dana (25 s)
**Screen:** Dana's browser, the issue list: Frontend, Backend, Payments and the issue without an area; no Security
issues (a caption points at the Area column). Then she opens the address of a pen test: "does not exist, or you
cannot open it".
**Narration:** "Dana is a developer. Her list has the developer areas and the issue without an area, and the count
matches. When she opens the link to a pen test, the issue does not exist for her. Not forbidden: not found. A record
she may not read never shows that it is there."
**Captions:** The filter runs in the database query: lists, counts, single records. / Not found, not forbidden.

### Scene 5: Sam, and a Deny (20 s)
**Screen:** Sam's browser: the list now includes Security, Vulnerabilities and Pen tests. He opens a pen test, changes
its priority and saves: "You may not change this record."
**Narration:** "Sam is a developer and on the Security team, so he sees everything. He can read the pen tests, but
when he tries to change one, the Deny wins. A Deny on any of a person's roles, anywhere above the record, always
wins."
**Caption:** Deny wins: across roles, and down the tree.

### Scene 6: No admin bypass (15 s)
**Screen:** Ann's browser, the issue list: only the issues outside Security.
**Narration:** "Ann administers the organization. She still sees Security only through a grant. Admins can give
themselves one, and that grant is in the audit log."
**Caption:** No admin bypass.

### Scene 7: What a developer writes (40 s)
**Screen:** code slides, each line highlighted as it is read.
1. `Program.cs`:
   ```csharp
   builder.Services.AddGroundUpSecurity(security => security
       .Container<Area>(c => c
           .Parent(a => a.ParentId)
           .Scope(a => a.ProjectId, ProjectScopeHierarchy.Key))
       .Secure<Issue>(s => s
           .Scope(i => i.ProjectId, ProjectScopeHierarchy.Key)
           .AccessKey(i => i.AreaId)
           .InContainer<Area>()
           .Permissions(IssuesRead, IssuesCreate, IssuesUpdate, IssuesDelete)
           .Mode(AccessMode.Explicit)));
   builder.Services.AddGroundUpSecurityPostgres<ProjectTrackerDbContext>();
   ```
2. The repository:
   ```csharp
   public sealed class IssueRepository : BaseSecuredRepository<Issue, IssueDto>
   ```
3. The database context:
   ```csharp
   SecurityModel.Apply(modelBuilder, OutboxModule);
   ```
**Narration:** "Here is what Project Tracker wrote. It names its container, the area, and the record it protects, the
issue: which column holds the scope, which holds the container, and which permissions apply. The repository derives
from BaseSecuredRepository instead of BaseTenantRepository. And the database context adds the grant tables. That is
all. Every list, count, fetch, update and delete is now filtered, inside the SQL query. It was measured on ten million
records before it was built, and it works with a separate database per case."
**Captions:** Your entities. GroundUp's mechanism. / Filtered inside the SQL query. / Measured on 10 million records.

### Scene 8: Where else it fits (15 s)
**Screen:** a slide with three columns: *Document review: levels of a case* / *HR: departments* / *Consulting: client
folders*. Below them: *Off · Implied · Explicit, per project, in settings*.
**Narration:** "Use it wherever some records belong to some people: the levels of a legal case, the departments of a
company, the folders of a client. Each project picks its mode: off, implied, or explicit."
**Caption:** Off, Implied or Explicit, per scope, in settings.

### Scene 9: End card (5 s)
**Screen:** *GroundUp: building blocks for enterprise software* / *Next: Observability*.
**Narration:** "That's object-level security in GroundUp."

---

## Questions for Rob
1. The voice: I would use **en-US-AndrewNeural** (a calm male voice) or **en-US-AvaNeural** (female). Preference?
2. The **Discover** examples (levels of a legal case) are public-facing here; fine to mention document review, or keep
   it generic?
3. Scene 6 says an admin's grant **is in the audit log**: true for grants (they are audited); adding the admin to
   Security team is not yet (GU-157). The narration only claims the grant. OK?
