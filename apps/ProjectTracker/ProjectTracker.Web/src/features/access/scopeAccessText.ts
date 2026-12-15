import type { ScopeItemDto, ScopeLevelDto, SessionScopeDto } from '../../api/types';

/**
 * Why the roles a person has here do not give a missing permission, or null when there is nothing to
 * add to "You need the permission …".
 *
 * - With the scope's implicit role (GU-116): the role they have here as a member of the parent, and
 *   that it does not include the missing permission, at any level.
 * - Otherwise, at a level that does not inherit roles (GU-105, agreed with Rob in task 13): roles held
 *   in the scope above count here only for entering it, adding or removing its members and giving roles
 *   (with auth.scopes.manage-below).
 *
 * Null at a level that inherits without an implicit role, or at the top.
 */
export function notInheritedText(
  scope: ScopeItemDto & { chain: ScopeItemDto[]; implicitRole?: SessionScopeDto['implicitRole'] },
  levels: readonly ScopeLevelDto[],
  missing: readonly string[] = [],
): string | null {
  const level = levels.find((l) => l.key === scope.levelKey);
  const parent = scope.chain[0];
  if (!level || !parent) {
    return null;
  }

  const noun = level.name.toLowerCase();
  const role = scope.implicitRole;
  if (role) {
    const lacks = missing.length > 0 ? `It does not include ${missing.join(', ')}. ` : '';
    return `You have the ${role.roleName} role in ${scope.name} as a member of ${role.parentName}. ${lacks}For more, ask for a role in this ${noun}.`;
  }

  if (level.inheritsRoles) {
    return null;
  }

  return (
    `${level.name} does not inherit roles: roles you hold in ${parent.name} do not count in ${scope.name}. ` +
    `From above you can only enter it, add or remove its members and give roles here. ` +
    `For anything else, ask for a role in this ${noun}.`
  );
}
