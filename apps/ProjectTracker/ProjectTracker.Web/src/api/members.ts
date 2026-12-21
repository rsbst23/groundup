import { apiFetch } from './client';
import type { ListState } from '../features/list/listSearch';
import { memberFilters, memberPermissionFilters } from '../features/members/memberFilters';
import { listPath, PAGE_SIZE, type PaginatedData } from './paging';
import { segment } from './query';
import type {
  AddableMemberDto,
  AddMemberOutcomeDto,
  EffectivePermissionDto,
  EntityRefDto,
  MemberRemovalDto,
  MembershipDto,
  TenantMemberDto,
  UserRoleDto,
} from './types';

/** A scope named by ?level=&scope= (GU-105): the current scope or one below it. */
export interface ScopeTarget {
  levelKey: string;
  scopeId: string;
}

/** &level=…&scope=… for a target, or nothing for the current scope. */
function targetQuery(at: ScopeTarget | undefined, first: boolean): string {
  if (!at) {
    return '';
  }
  const query = new URLSearchParams({ level: at.levelKey, scope: at.scopeId }).toString();
  return `${first ? '?' : '&'}${query}`;
}

/**
 * GET /api/members: the current tenant's Active and Pending members (by email unless sorted). Sort:
 * email, displayName, status; filter: status, email and displayName (nested, the Name and Email columns, GU-92B);
 * search: email and display name. Needs auth.members.read.
 */
export async function listMembers(state: ListState, signal?: AbortSignal): Promise<PaginatedData<TenantMemberDto>> {
  return (await apiFetch<PaginatedData<TenantMemberDto>>(listPath('/api/members', state, PAGE_SIZE, { filters: memberFilters }), { signal })).data;
}

/**
 * DELETE /api/members/{userId}: removes the member and all their roles; their sessions for the
 * tenant end. Needs auth.members.delete and the right to remove each role they hold.
 */
export async function removeMember(userId: string): Promise<MemberRemovalDto> {
  const result = await apiFetch<MemberRemovalDto | null>(`/api/members/${segment(userId)}`, { method: 'DELETE' });
  // GU-116: true when the person keeps access through the scope's implicit role
  return { keepsImplicitRole: result.data?.keepsImplicitRole ?? false };
}

/**
 * GET /api/members/candidates (GU-105): people who meet the level's membership rule and are not
 * members here yet, by email unless sorted. Sort: email, displayName; search: email and display name.
 * Same rights as adding members.
 */
export async function listMemberCandidates(state: ListState, signal?: AbortSignal): Promise<PaginatedData<AddableMemberDto>> {
  return (await apiFetch<PaginatedData<AddableMemberDto>>(listPath('/api/members/candidates', state), { signal })).data;
}

/**
 * GET /api/members/grantable-roles (GU-105): the roles the caller may give at the current scope, by
 * name. Needs no read permission (someone managing members from above sees what they may give).
 */
export async function listGrantableRoles(signal?: AbortSignal): Promise<EntityRefDto[]> {
  return (await apiFetch<EntityRefDto[]>('/api/members/grantable-roles', { signal })).data ?? [];
}

/**
 * POST /api/members/bulk (GU-105): adds up to 100 people at the current scope, optionally giving each
 * a role there. Those who can be added are; the answer reports every person.
 */
export async function addMembers(userIds: string[], roleId?: string): Promise<AddMemberOutcomeDto[]> {
  return (
    await apiFetch<AddMemberOutcomeDto[]>('/api/members/bulk', { method: 'POST', body: { userIds, roleId: roleId ?? null } })
  ).data;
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
  at?: ScopeTarget,
): Promise<PaginatedData<EffectivePermissionDto>> {
  // The Effect column's filter (several effects, GU-92B) goes with the paging; the module is the filter above the table
  const base = listPath(
    `/api/members/${segment(userId)}/permissions`,
    { page: state.page, sort: state.sort, q: state.q, pageSize: state.pageSize, filters: state.filters },
    PAGE_SIZE,
    { filters: memberPermissionFilters },
  );
  const filters = new URLSearchParams();
  if (state.module) {
    filters.set('filters[module]', state.module);
  }
  const path = (filters.size > 0 ? `${base}&${filters}` : base) + targetQuery(at, false);
  return (await apiFetch<PaginatedData<EffectivePermissionDto>>(path, { signal })).data;
}

/** POST /api/members/{userId}/roles/{roleId}: grants the role (source Manual), here or at `at`. */
export async function addMemberRole(userId: string, roleId: string, at?: ScopeTarget): Promise<UserRoleDto> {
  const path = `/api/members/${segment(userId)}/roles/${segment(roleId)}${targetQuery(at, true)}`;
  return (await apiFetch<UserRoleDto>(path, { method: 'POST' })).data;
}

/** DELETE /api/members/{userId}/roles/{roleId}: removes the role, whatever its sources, here or at `at`. */
export async function removeMemberRole(userId: string, roleId: string, at?: ScopeTarget): Promise<void> {
  await apiFetch<unknown>(`/api/members/${segment(userId)}/roles/${segment(roleId)}${targetQuery(at, true)}`, { method: 'DELETE' });
}

/** GET /api/system/members (GU-105): the System members with their System roles. System Admins only. */
export async function listSystemMembers(state: ListState, signal?: AbortSignal): Promise<PaginatedData<TenantMemberDto>> {
  return (await apiFetch<PaginatedData<TenantMemberDto>>(listPath('/api/system/members', state), { signal })).data;
}

/** POST /api/system/members: adds a user who has signed in at least once, by email. 404 for an unknown email. */
export async function addSystemMember(email: string): Promise<MembershipDto> {
  return (await apiFetch<MembershipDto>('/api/system/members', { method: 'POST', body: { email } })).data;
}

/** DELETE /api/system/members/{userId}: 409 LAST_SUPERADMIN for the last active System Admin. */
export async function removeSystemMember(userId: string): Promise<void> {
  await apiFetch<unknown>(`/api/system/members/${segment(userId)}`, { method: 'DELETE' });
}
