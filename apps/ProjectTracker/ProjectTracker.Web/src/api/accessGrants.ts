import { apiFetch } from './client';
import { segment, withQuery } from './query';

/**
 * A grant that counts for an item (GU-40, the framework's `/api/access-grants`): a role given a policy on it, its own
 * or inherited from a container above it. A grant narrows only: it decides which records of a scope a role's
 * members see and change, never more than their roles allow.
 */
export interface AccessGrantDto {
  id: string;
  itemType: string;
  /** The item it was made on: the item asked about, or a container above it. */
  itemId: string;
  scopeId: string;
  roleId: string;
  policyId: string;
  /** True when it was made on a container above the item asked about. */
  inherited: boolean;
}

/** A scope's grant change waiting to be applied (Deferred recompute). */
export interface PendingAccessChangeDto {
  id: string;
  itemType: string;
  rootItemId: string;
  requestedAt: string;
  requestedBy: string | null;
  /** 0 waiting, 1 being applied (applied ones are not listed). */
  status: number;
}

/** GET /api/access-grants: the grants that count for an item. Needs security.grants.read at the item's scope. */
export async function listAccessGrants(itemType: string, itemId: string, signal?: AbortSignal): Promise<AccessGrantDto[]> {
  return (await apiFetch<AccessGrantDto[]>(withQuery('/api/access-grants', { itemType, itemId }), { signal })).data;
}

/** POST /api/access-grants: gives a role a policy on an item. Needs security.grants.create. */
export async function grantAccess(request: { itemType: string; itemId: string; roleId: string; policyId: string }): Promise<AccessGrantDto> {
  return (await apiFetch<AccessGrantDto>('/api/access-grants', { method: 'POST', body: request })).data;
}

/** DELETE /api/access-grants/{id}: removes a grant. Needs security.grants.delete. */
export async function revokeAccess(grantId: string): Promise<void> {
  await apiFetch<unknown>(`/api/access-grants/${segment(grantId)}`, { method: 'DELETE' });
}

/** GET /api/access-grants/pending: a scope's grant changes waiting to be applied. Needs security.grants.read. */
export async function listPendingAccessChanges(scope: { levelKey: string; scopeId: string }, signal?: AbortSignal): Promise<PendingAccessChangeDto[]> {
  const path = withQuery('/api/access-grants/pending', { levelKey: scope.levelKey, scopeId: scope.scopeId });
  return (await apiFetch<PendingAccessChangeDto[]>(path, { signal })).data;
}

/** POST /api/access-grants/apply: applies a scope's waiting changes in the background (202). Needs security.grants.apply. */
export async function applyAccessChanges(scope: { levelKey: string; scopeId: string }): Promise<void> {
  await apiFetch<unknown>('/api/access-grants/apply', { method: 'POST', body: { levelKey: scope.levelKey, scopeId: scope.scopeId } });
}
