import { queryOptions, useMutation, useQueryClient } from '@tanstack/react-query';
import { getImplicitRole, setImplicitRole, type ScopeKey } from '../../api/scopeAccess';
import type { ImplicitRoleDto, SessionScopeDto, TenantRoleDto } from '../../api/types';
import { membersKey, rolesKey } from '../members/membersQuery';
import { onSessionRefreshed } from '../session/sessionQuery';

/** Every implicit-role query key starts with this. */
export const scopeAccessKey = ['scope-access'] as const;

/** The scope's implicit role (GU-116): the role every member of the parent holds here, or null. */
export function implicitRoleQueryOptions({ levelKey, scopeId }: ScopeKey) {
  return queryOptions({
    queryKey: [...scopeAccessKey, levelKey, scopeId] as const,
    queryFn: ({ signal }) => getImplicitRole({ levelKey, scopeId }, signal),
  });
}

/**
 * Sets or clears the scope's implicit role. Afterwards the scope picker's lists, the roles (their use)
 * and the members reload, and so does your own session: your access here may have changed.
 */
export function useSetImplicitRole(scope: ScopeKey) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (roleId: string | null) => setImplicitRole(scope, roleId),
    onSuccess: async (saved) => {
      queryClient.setQueryData(implicitRoleQueryOptions(scope).queryKey, saved);
      await Promise.all([
        queryClient.invalidateQueries({ queryKey: ['scopes'] }),
        queryClient.invalidateQueries({ queryKey: rolesKey }),
        queryClient.invalidateQueries({ queryKey: membersKey }),
        onSessionRefreshed(queryClient),
      ]);
    },
  });
}

/**
 * The parent scope whose members an implicit role here would reach: the scope directly above, when
 * it is below System. Null for System and for top-level organizations, which have no implicit role.
 */
export function implicitRoleParent(scope: SessionScopeDto | null | undefined): { levelKey: string; scopeId: string; name: string } | null {
  const parent = scope?.chain[0];
  return parent && parent.levelKey !== 'system' ? parent : null;
}

/** The roles that can be the members' role here: assignable at this scope's level and not built in, by name. */
export function implicitRoleChoices(roles: TenantRoleDto[], levelKey: string): TenantRoleDto[] {
  return roles
    .filter((r) => !r.isSystem && r.assignableLevelKey === levelKey)
    .sort((a, b) => a.name.localeCompare(b.name));
}

/**
 * The Members page's note after a removal (GU-116): when the person keeps the scope's implicit role as a
 * member of the scope above, they can still open it. Null otherwise.
 */
export function removedNotice(
  name: string,
  scope: { name: string; chain: { name: string }[] },
  keepsImplicitRole: boolean,
): string | null {
  const parent = scope.chain[0]?.name;
  return keepsImplicitRole && parent
    ? `${name} is no longer a member of ${scope.name}, but can still open it as a member of ${parent} (see Access).`
    : null;
}

/** The page's sentence about the current access: who gets in, and as what. */
export function accessText(current: ImplicitRoleDto | null, parentName: string, scopeName: string): string {
  return current
    ? `Every member of ${parentName} has the ${current.roleName} role in ${scopeName}, without being listed on Members.`
    : `Private: only the people on ${scopeName}'s Members page, and the Admins of ${parentName} and above, can open ${scopeName}.`;
}
