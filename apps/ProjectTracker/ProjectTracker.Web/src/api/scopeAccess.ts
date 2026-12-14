import { apiFetch } from './client';
import { segment } from './query';
import type { ImplicitRoleDto } from './types';

/** A scope by its level key and id. */
export interface ScopeKey {
  levelKey: string;
  scopeId: string;
}

function implicitRolePath(scope: ScopeKey): string {
  return `/api/scopes/${segment(scope.levelKey)}/${segment(scope.scopeId)}/implicit-role`;
}

/**
 * GET /api/scopes/{levelKey}/{scopeId}/implicit-role (GU-116): the role every member of the parent
 * scope holds here, or null for none. Anyone who may enter the scope may read it.
 */
export async function getImplicitRole(scope: ScopeKey, signal?: AbortSignal): Promise<ImplicitRoleDto | null> {
  return (await apiFetch<ImplicitRoleDto | null>(implicitRolePath(scope), { signal })).data ?? null;
}

/**
 * PUT /api/scopes/{levelKey}/{scopeId}/implicit-role (GU-116): sets the role every member of the parent
 * scope holds here, or clears it with null. Needs the right to grant the role here.
 */
export async function setImplicitRole(scope: ScopeKey, roleId: string | null): Promise<ImplicitRoleDto | null> {
  return (await apiFetch<ImplicitRoleDto | null>(implicitRolePath(scope), { method: 'PUT', body: { roleId } })).data ?? null;
}
