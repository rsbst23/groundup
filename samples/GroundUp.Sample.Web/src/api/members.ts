import { apiFetch } from './client';
import type { ListState } from '../features/list/listSearch';
import { listPath, type PaginatedData } from './paging';
import { segment } from './query';
import type { EffectivePermissionDto, TenantMemberDto, UserRoleDto } from './types';

/**
 * GET /api/members: the current tenant's Active and Pending members (by email unless sorted). Sort:
 * email, displayName, status; filter: status; search: email and display name. Needs auth.members.read.
 */
export async function listMembers(state: ListState, signal?: AbortSignal): Promise<PaginatedData<TenantMemberDto>> {
  return (await apiFetch<PaginatedData<TenantMemberDto>>(listPath('/api/members', state), { signal })).data;
}

/**
 * DELETE /api/members/{userId}: removes the member and all their roles; their sessions for the
 * tenant end. Needs auth.members.manage and the right to remove each role they hold.
 */
export async function removeMember(userId: string): Promise<void> {
  await apiFetch<unknown>(`/api/members/${segment(userId)}`, { method: 'DELETE' });
}

/** GET /api/members/{userId}: one Active or Pending member (GU-103). 404 for someone who is not a member. Needs auth.members.read. */
export async function getMember(userId: string, signal?: AbortSignal): Promise<TenantMemberDto> {
  return (await apiFetch<TenantMemberDto>(`/api/members/${segment(userId)}`, { signal })).data;
}

/** A view of a member's permissions: the list view, where `status` is the effect filter (an EffectiveDecision), plus a module. */
export interface MemberPermissionsState extends ListState {
  module?: string;
}

/**
 * GET /api/members/{userId}/permissions (GU-103): every catalogue permission with its outcome, the
 * reason and the grants behind it; by module then key unless sorted. Sort: key, name, module, effect;
 * filter: module, effect; search: key and name. Needs auth.members.read and auth.permissions.read.
 */
export async function getMemberPermissions(
  userId: string,
  state: MemberPermissionsState,
  signal?: AbortSignal,
): Promise<PaginatedData<EffectivePermissionDto>> {
  const base = listPath(`/api/members/${segment(userId)}/permissions`, { page: state.page, sort: state.sort, q: state.q });
  const filters = new URLSearchParams();
  if (state.status !== undefined) {
    filters.set('filters[effect]', String(state.status));
  }
  if (state.module) {
    filters.set('filters[module]', state.module);
  }
  const path = filters.size > 0 ? `${base}&${filters}` : base;
  return (await apiFetch<PaginatedData<EffectivePermissionDto>>(path, { signal })).data;
}

/** POST /api/members/{userId}/roles/{roleId}: grants the role (source Manual). */
export async function addMemberRole(userId: string, roleId: string): Promise<UserRoleDto> {
  return (await apiFetch<UserRoleDto>(`/api/members/${segment(userId)}/roles/${segment(roleId)}`, { method: 'POST' })).data;
}

/** DELETE /api/members/{userId}/roles/{roleId}: removes the role, whatever its sources. */
export async function removeMemberRole(userId: string, roleId: string): Promise<void> {
  await apiFetch<unknown>(`/api/members/${segment(userId)}/roles/${segment(roleId)}`, { method: 'DELETE' });
}
