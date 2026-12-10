# Follow-up stories from GU-105 (to create in Jira under GU-85)

The Jira connection was down when Rob agreed these (task 13); create them, then delete this file.

## Related permissions: declare which permissions go together, and suggest them in the policy editor

**Why.** Permissions stay fine-grained so admins can control access precisely (agreed with Rob). But some only work together: `auth.members.manage` is little use without `auth.members.read`; `auth.roles.assign` needs `auth.members.read` and `auth.roles.read`. Nothing tells an admin building a policy which permissions belong together.

**Scope.**
- Permission definitions in code declare `requires` (keys it needs to be useful) and optionally `suggests` (keys usually added with it). GroundUp declares them for its own keys; apps declare them for theirs, next to where they define the permissions.
- The catalogue API returns them.
- Policy editor: when a permission is added, show "Usually added with: ..." with an **Add these** button; before saving, warn when a permission lacks one it requires (warn, do not block).
- Validate at startup that every key named in `requires` or `suggests` exists.
- Later, optional: named sets ("Member manager") built on the same data.
- Tests: unit (catalogue, validation), integration (catalogue API), web (editor suggestions and warning).

## Explain refusals: say why a permission held elsewhere does not count here

**Why.** GU-105 lets a right held above count below only for entering a scope, managing its members and giving roles. Someone who holds a permission in a parent scope but not at the current one (a Tenant Admin in a workspace, which does not inherit roles) gets a plain 403 and does not know why. The sample console explains this in the browser for its own pages; it should come from the server so every client and SDK caller gets it.

**Scope.**
- When a permission check fails, look for where the caller holds the key on the scope's chain.
- If it is held above but does not count, the 403 carries a reason code (for example `HELD_ABOVE_NOT_INHERITED`) and names the scope where it is held and the level that does not inherit.
- Other reasons worth naming: denied by a policy (which one), held only through a Pending membership.
- The extra lookup runs only on a refusal.
- The web console's error panel shows the reason; the browser-side text added in GU-105 is replaced.
- Localizable messages (resource strings).
- Tests: unit (each reason), integration (a 403 at a workspace for a Tenant Admin), web.
