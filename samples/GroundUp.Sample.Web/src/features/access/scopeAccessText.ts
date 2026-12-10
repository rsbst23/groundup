import type { ScopeItemDto, ScopeLevelDto } from '../../api/types';

/**
 * Why a role held above does not help at the current scope (GU-105, agreed with Rob in task 13): at a
 * level that does not inherit roles, roles held in the scope above count here only for entering it,
 * adding or removing its members and giving roles (with auth.scopes.manage-below). Null at a level
 * that inherits, or at the top.
 */
export function notInheritedText(scope: ScopeItemDto & { chain: ScopeItemDto[] }, levels: readonly ScopeLevelDto[]): string | null {
  const level = levels.find((l) => l.key === scope.levelKey);
  const parent = scope.chain[0];
  if (!level || level.inheritsRoles || !parent) {
    return null;
  }
  const noun = level.name.toLowerCase();
  return (
    `${level.name} does not inherit roles: roles you hold in ${parent.name} do not count in ${scope.name}. ` +
    `From above you can only enter it, add or remove its members and give roles here. ` +
    `For anything else, ask for a role in this ${noun}.`
  );
}
