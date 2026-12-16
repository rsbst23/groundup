# Requirements: Consistent Permission Keys and Related Permissions (GU-118, GU-110)

## Context

Project Tracker (GU-114) is at its fourth story. Rob's rule for permissions: **be consistent**; special cases become unwieldy over time. He prefers **discrete operations** (`read`, `create`, `update`, `delete`) with an experience that makes it easy to roll them up, and wants to **follow AWS**.

What AWS does, and what this phase copies:

- Every operation is its own action (`s3:GetObject`, `s3:PutObject`, `s3:DeleteObject`). One action never implies another. `PutObject` does not allow `GetObject`; you grant each one.
- Each action has an **access level** (List, Read, Write, Permissions management, Tagging). The console groups a service's actions by access level, and one checkbox selects a whole group or the whole service.
- Ready-made roll-ups (ReadOnlyAccess and so on) are only a convenience: they expand to discrete actions stored in the policy. The check never infers anything.

What exists today (main after GU-117):

- 22 keys in `PermissionKeysAuth` (`src/GroundUp.Auth.Core`), settings keys included. The key names follow no single rule: `write` (create and update together), `manage` (remove, or set and clear), `send`, `assign-system`, and the suffix `-below`.
- **One implied key**: the settings authorizer allows a read with `settings.read` or `settings.manage`, and `manage-below` counts as `read-below`. No other key does this.
- `auth.permissions.write` actually guards **policies** (create, change, delete). `auth.permissions.read` guards both the catalogue and the policies list.
- `Permission` has `Key`, `Name`, `Description`, `Module`. `PermissionKeysAuth.All` is a list of tuples that `DefaultPermissionSeeder` adds to the database. The seeder **adds and renames only**; nothing removes a key that is gone from the list (GU-118's text assumes it does).
- The catalogue API (`GET /api/permissions`, paged) and the policy editor (two tables: Available and In this policy, with Module filter, search, per-row **Add** and **Add all N shown**) show key, name, description, module.
- 41 `[RequiresPermission]` uses; the web app's `PermissionKeys`, the gear's `anyOf` lists, e2e specs, TESTING.md and the API guide name keys.
- No module or app can contribute its own permission definitions except through `PermissionKeysAuth`.

## Decisions (with Rob)

| # | Decision |
|---|---|
| D1 | **One convention.** A key is `{module}.{resource}.{operation}`, or `{module}.{operation}` when the module has a single resource (`settings.read`). Standard operations: `read`, `create`, `update`, `delete`. Other verbs only for actions that are not one of these, each listed in the convention with its reason: `assign`, `delegate`, `revoke`. |
| D2 | **Discrete operations, never implied.** A key allows only its own operation. `create`, `update` and `delete` do not imply `read`. The "manage implies read" rule in the settings authorizer is removed. |
| D3 | **Access levels, as AWS** (checked against AWS's service authorization reference). Every permission declares one: **Read**, **Write** or **Permissions management**. `read` is Read; `create`, `update`, `delete`, `revoke` are Write; `assign`, `delegate` and everything that changes who may do what (policies) are Permissions management. The policy editor groups and selects by access level. |
| D4 | **Roll-ups are an experience, not a key.** The editor can add a whole access level, a resource, a module, or presets (Read only, Read and write, Full access) in one click. They add discrete keys to the policy; the check never sees a roll-up. |
| D5 | **`requires` is advice.** A permission names the keys it is not much use without (`settings.update` needs `settings.read`). The editor warns when a policy lacks one, offers **Add these**, and never blocks saving. `suggests` waits until a real case needs it. |
| D6 | **Renames.** `auth.permissions.write` becomes `auth.policies.create`, `update`, `delete`, and `auth.policies.read` is new beside `auth.permissions.read` (the catalogue). `auth.scopes.manage-below` becomes `auth.scopes.delegate`. `invitations.send` becomes `invitations.create`. The `-below` settings keys become their own resource: `settings.below.read`, `settings.below.update`, `settings.below.delete`. Full table below. |
| D7 | **Resend and regenerate are `update`; withdraw is `revoke`.** The one extra verb for invitations and join links. |
| D8 | **No definitions for settings definitions.** Creating and changing definitions stays `[RequiresSystemAdmin]`; no `settings.definitions.*` keys. |
| D9 | **Descriptions are required and detailed**, for people and for translators. Every permission has a **Name** (short label), a **Description** (what it allows, where it shows up in the app, what it does not include, what it is usually used with) and a **TranslatorNote** (context for a translator or an LLM; never shown to users). A unit test enforces all three. GU-99 and GU-120 later move the same texts into resource files. |
| D10 | **No data migration.** Nothing is deployed: keys change in code and seeders, and the dev environment is reset (`dev-reset.ps1`, then `dev-setup.ps1`). The old rename list (`settings.manage.tenant` to `settings.manage`) goes with the key it points at. A startup warning names stored permissions that no definition lists, so a stale database is visible. The catalogue does not delete anything (correction of GU-118's text). |
| D11 | **Contributed definitions.** A module or an app registers its permission definitions (key, name, description, translator note, access level, requires) through one registration; the seeder, the catalogue and the validation use that set. GroundUp's own keys use it too. |
| D12 | **Only keys that something enforces.** Seven old keys guard nothing today and are dropped, so their nine new names (`auth.users.*` 4, `auth.tenants.*` 4, `auth.system-roles.assign`) do not exist: `auth.users.read`, `write`, `delete`, `auth.tenants.read`, `write`, `delete` and `auth.roles.assign-system`. System roles are granted under `[RequiresSystemAdmin]`, and no endpoint checks the others. A key is added in the story that enforces it, with its text. The System-only mechanism (hidden from a tenant's catalogue, never added to a tenant policy) stays, with no key using it yet. |

## The mapping (every old key)

Access levels: R = Read, W = Write, P = Permissions management. No key is System-only after D12.

| Old key | New key(s) | Level |
|---|---|---|
| `auth.users.read`, `write`, `delete`; `auth.tenants.read`, `write`, `delete`; `auth.roles.assign-system` | dropped (D12): nothing enforces them | |
| `auth.roles.read` | `auth.roles.read` | R |
| `auth.roles.write` (also attached and detached policies) | `auth.roles.create`, `auth.roles.update` (the role's name and description) | W |
| (new, split from `auth.roles.write`) | `auth.role-policies.create` (attach a policy to a role), `auth.role-policies.delete` (detach it) | P |
| `auth.roles.delete` | `auth.roles.delete` | W |
| `auth.roles.assign` | `auth.roles.assign` | P |
| `auth.members.read` | `auth.members.read` | R |
| `auth.members.manage` (add and remove) | `auth.members.create` (add one, add several, list the candidates), `auth.members.delete` (remove) | W, W |
| `auth.invitations.send` (list, create, resend, revoke) | `auth.invitations.read`, `auth.invitations.create`, `auth.invitations.update` (resend), `auth.invitations.revoke` | R, W, W, W |
| `auth.joinlinks.manage` (list, create, regenerate, revoke) | `auth.joinlinks.read`, `auth.joinlinks.create`, `auth.joinlinks.update` (regenerate), `auth.joinlinks.revoke` | R, W, W, W |
| `auth.scopes.manage-below` | `auth.scopes.delegate` | P |
| `auth.permissions.read` | `auth.permissions.read` (the catalogue), `auth.policies.read` (new: the policies) | R |
| `auth.permissions.write` | `auth.policies.create`, `auth.policies.update`, `auth.policies.delete` | P |
| `settings.read` | `settings.read` | R |
| `settings.manage` (set and clear) | `settings.update` (set a value), `settings.delete` (clear a value) | W |
| `settings.read-below` | `settings.below.read` | R |
| `settings.manage-below` | `settings.below.update`, `settings.below.delete` | W |

22 keys become 30 (7 old keys are dropped; the other 15 are renamed, split or kept). Built-in Admin roles hold every key, so they are unchanged.

## Requirements

### Requirement 1: One convention, written down and enforced

**User story:** As a framework developer, I want one rule for naming permissions, so that a new key is never a special case.

1. The convention (D1) is written in CLAUDE.md and the project rules: the allowed forms, the standard operations, the extra verbs with the reason for each, and the access levels (D3).
2. A unit test reads every registered definition, in GroundUp and in Project Tracker, and fails the build when a key does not follow the convention (shape, an operation that is neither standard nor listed, upper case, a duplicate).
3. The same test fails when a definition has no access level, or an access level that does not fit its operation (a `read` that is not Read; a `create`, `update`, `delete` or `revoke` that is Read).
4. Adding a new verb means adding it, with its reason, to the list in one place; the convention text and the test read that list.

### Requirement 2: The keys are renamed everywhere

**User story:** As an administrator, I want each permission to mean one thing, so that I can grant exactly what a person needs.

1. Every old key in the mapping is replaced by its new key(s) in `PermissionKeysAuth`, the seeder, every `[RequiresPermission]`, service checks, and the System-only set, which is empty.
2. A call that needed `auth.members.manage` to remove a member needs `auth.members.delete`, and to add one `auth.members.create`; listing invitations needs `auth.invitations.read` (it no longer needs `send`); the same for join links; a policy's create, change and delete need the `auth.policies.*` keys, and listing policies needs `auth.policies.read`; the catalogue needs `auth.permissions.read`.
3. The old keys do not exist after a reset: not in the catalogue, not in the code. The old `RenamedKeys` entry is removed.
4. A startup warning logs, once, each stored permission that no definition lists, saying that a reset is needed after an upgrade from before this story.
5. The web app's `PermissionKeys`, the gear's and Project settings' `anyOf` lists, the buttons that check a key, TESTING.md, the API guide (`MANUAL_TESTING.md`) and the e2e specs use the new keys.

### Requirement 3: Nothing is implied

**User story:** As an administrator, I want a permission to allow only what its name says.

1. The settings authorizer checks `settings.update` to set a value and `settings.delete` to clear one. `settings.read` is the only key that reads a value at the scope itself. `settings.below.read`, `settings.below.update` and `settings.below.delete` do the same in the scopes below. `auth.scopes.delegate` still lets someone see the scopes below in the tree.
2. Someone with `settings.update` and no `settings.read` can set a value they cannot read; the API refuses the read. The same holds for every other resource.
3. A Deny on a key refuses that key only.
4. Tests cover each key at the scope, above (the `below` keys), and with a Deny; a test shows `settings.update` alone does not read.

### Requirement 4: Every permission is described, for people and for translators

**User story:** As someone building a policy, I want to understand what a permission means; as someone sending the app to be translated, I want the text to carry enough context.

1. Each definition has a Name (at most 40 characters), a Description and a TranslatorNote, all in English, all required.
2. The Description says: what the permission allows; where it shows (the page or button, in the app's words); what it does not include (for example "Does not allow reading them: that needs Read Settings"); and which permissions it is usually used with.
3. The TranslatorNote says what each term means in the app (policy, scope, organization, project, System Admin), which names stay untranslated, and the tone (a label, a tooltip, a sentence). It is not stored in the database and not returned by the catalogue API; it lives with the definition, for the export to resource files in GU-99 and GU-120.
4. A unit test fails when a definition has no Name, Description or TranslatorNote, when a Name is over 40 characters, when a Description is under 60 characters or equals its Name, or when a TranslatorNote is empty.
5. The texts of all 30 GroundUp keys are written to this standard. Project Tracker adds none in this phase.

### Requirement 5: Definitions are contributed, not listed in one class

**User story:** As an application developer, I want to declare my own permissions next to the code that checks them, with the same rules as the framework's.

1. A module or an app registers definitions through one extension (design chooses the shape). The seeder adds every registered definition that is missing and updates the Name, Description, Module, access level and requires of the ones present.
2. `PermissionKeysAuth.All` is replaced by definitions registered through the same extension, so the framework is its own first user.
3. The convention, description and requires tests run over all registered definitions.
4. The permission row keeps its key stable: policies that hold a key keep it across updates of its text.

### Requirement 6: Related permissions (`requires`)

**User story:** As someone building a policy, I want to be told which permissions belong together.

1. A definition may name `requires`: keys it is not much use without. GroundUp declares them for its own keys; the rule is that every `create`, `update`, `delete` and `revoke` of a resource requires that resource's `read`, plus the cross-resource cases in the design (for example `auth.roles.assign` requires `auth.members.read` and `auth.roles.read`).
2. At startup, every key named in `requires` must be registered, must not name itself, and must not form a cycle; otherwise the application stops with a message naming the key.
3. The catalogue API returns, for each permission, its resource, its access level and its `requires`.
4. `requires` changes no decision: the permission check ignores it.

### Requirement 7: The policy editor, as AWS's

**User story:** As an administrator, I want to build a policy by access level and see what is missing, so that I do not have to know every key.

1. The **Available** table shows each permission's resource and access level, and can be filtered by module, resource and access level (as well as the search it has). The address keeps the filters.
2. **Add all N shown** adds every permission the current filters show. With a module chosen, three buttons add that module's permissions at once: **Read only** (Read), **Read and write** (Read and Write), **Full access** (every level). They add discrete permissions to the policy as unsaved changes, and **Discard** removes them.
3. A permission added to the policy whose `requires` are not all in the policy shows **Needs: settings.read** on its row, in words (the Name, with the key in the tooltip), with **Add these** (adds the missing ones).
4. Before **Save**, if any permission lacks a required one, a notice lists them with **Add these**; **Save** still works. The notice says it looks at this policy only: a role can hold other policies that grant the missing permission.
5. A permission that is Denied does not count as present for another permission's `requires`.
6. The In this policy table groups or shows the access level of each permission, and a summary line counts allowed and denied by access level (for example "Read 4 · Write 3 · Permissions management 0").
7. A person who lacks `auth.policies.update` sees all of it read-only, as today.

### Requirement 8: Tests and guides

1. **Framework unit:** the convention, the descriptions, the `requires` validation, the authorizer without implied keys, the seeder updating text and warning about stale keys.
2. **Framework integration:** the catalogue API (fields, filters, paging; System-only keys hidden, tested with a test-only definition), each endpoint refused without its new key and allowed with it, tenant isolation and the Deny unchanged.
3. **Web unit:** the key table, `can` checks, the roll-up buttons' sets, the warning's logic.
4. **e2e:** the existing specs on the new keys; a new Part 12 spec: build a policy by access level, see the warning, add the missing key, save.
5. **TESTING.md** gets Part 12 "Permission keys and the policy editor" (access levels, roll-ups, the warning, a person with update but not read); the API guide's key names are updated.

## Out of scope

- Localizing permission names (GU-99) and translator comments for every other string (GU-120): this phase writes the English source and the TranslatorNote only.
- Setting explanations (GU-119).
- `suggests`, named permission sets ("Member manager"), and showing `requires` in the role's effective-permissions view: later, when a real case needs them.
- Project Tracker's own permissions (GU-113 and GU-92 add them, with this convention).
- Removing a permission row from the database when its definition goes (a reset does it in dev; production upgrade handling comes with the first deployment).

## Phase breakdown (PRs)

| PR | Content |
|---|---|
| 118a | Requirement 1 and 5 (convention in CLAUDE.md, the definition type with level, description and note, the registration), Requirement 2 for framework code, Requirement 3, Requirement 4 for the 29 keys; dev reset |
| 118b | The web app, e2e, TESTING.md and the API guide on the new keys |
| 110a | Requirement 6: `requires`, startup validation, catalogue fields |
| 110b | Requirement 7 and Part 12: the policy editor, tests, e2e |

## Settled with Rob, by AWS's example

1. **Attaching a policy to a role is its own permission**, as in AWS (`iam:AttachRolePolicy` is separate from `iam:UpdateRole`, and rated Permissions management): `auth.role-policies.create` and `delete`. `auth.roles.update` covers only the role's name and description.
2. **Revoke is Write**: AWS Organizations rates sending an invitation and `CancelHandshake` both Write.
3. `auth.permissions.read` (the catalogue) and `auth.policies.read` (the policies) are separate; a person building policies needs both, so `auth.policies.create` and `update` require both. `auth.role-policies.create` requires `auth.roles.read` and `auth.policies.read`.
4. **One level per key.** AWS lets an action carry two levels (`AttachRolePolicy` is "Permissions management, Write"). Ours carries one, the more sensitive; if the editor later needs both, a key can list several.
