import type { ListState } from '../features/list/listSearch';
import { apiFetch } from './client';
import { listPath, pagedPath, PAGE_SIZE, type PaginatedData } from './paging';
import { segment } from './query';
import type { CreatePolicyRequest, PermissionDto, PolicyDetailDto, TenantPolicyDto, UpdatePolicyRequest } from './types';

/** The API's largest page; the attach picker shows at most this many policies, by name. */
export const MAX_POLICIES = 100;

/** GET /api/policies: the current tenant's policies by name, for pickers. Needs auth.policies.read. */
export async function listAllPolicies(signal?: AbortSignal): Promise<TenantPolicyDto[]> {
  return (await apiFetch<PaginatedData<TenantPolicyDto>>(pagedPath('/api/policies', 1, MAX_POLICIES), { signal })).data.items;
}

/**
 * GET /api/policies for the Policies table (GU-97): by name unless sorted. Sort: name, roleCount,
 * permissionCount; search: name and description. Needs auth.policies.read.
 */
export async function listPolicyPage(state: ListState, signal?: AbortSignal): Promise<PaginatedData<TenantPolicyDto>> {
  return (await apiFetch<PaginatedData<TenantPolicyDto>>(listPath('/api/policies', state), { signal })).data;
}

/** GET /api/policies/{id}: the permissions and the roles using it. */
export async function getPolicy(policyId: string, signal?: AbortSignal): Promise<PolicyDetailDto> {
  return (await apiFetch<PolicyDetailDto>(`/api/policies/${segment(policyId)}`, { signal })).data;
}

/** POST /api/policies. Needs auth.policies.create; 409 POLICY_NAME_TAKEN; 403 PERMISSION_NOT_HELD. */
export async function createPolicy(request: CreatePolicyRequest): Promise<PolicyDetailDto> {
  return (await apiFetch<PolicyDetailDto>('/api/policies', { method: 'POST', body: request })).data;
}

/** PUT /api/policies/{id}: name and description. */
export async function updatePolicy(policyId: string, request: UpdatePolicyRequest): Promise<PolicyDetailDto> {
  return (await apiFetch<PolicyDetailDto>(`/api/policies/${segment(policyId)}`, { method: 'PUT', body: request })).data;
}

/**
 * PUT /api/policies/{id}/permissions: replaces the set, allowed and denied keys (GU-103). 403
 * PERMISSION_NOT_HELD past the escalation guard (new Allows and lifted Denies); 400 for a key in both.
 */
export async function setPolicyPermissions(
  policyId: string,
  permissionKeys: string[],
  deniedPermissionKeys: string[] = [],
): Promise<PolicyDetailDto> {
  return (
    await apiFetch<PolicyDetailDto>(`/api/policies/${segment(policyId)}/permissions`, {
      method: 'PUT',
      body: { permissionKeys, deniedPermissionKeys },
    })
  ).data;
}

/** DELETE /api/policies/{id}. 409 POLICY_IN_USE with the roles in `errors`. */
export async function deletePolicy(policyId: string): Promise<void> {
  await apiFetch<unknown>(`/api/policies/${segment(policyId)}`, { method: 'DELETE' });
}

/** A view of the permission catalogue: the list view plus module, resource and access-level filters (GU-118). */
export interface CatalogState extends ListState {
  module?: string;
  resource?: string;
  /** A PermissionAccessLevel number. */
  level?: number;
}
/** The API's largest page; "Add all matching" and the roll-ups fetch by this size. */
export const CATALOG_FETCH_SIZE = 100;
/** "Add all matching" is refused above this many permissions: narrow the filters first. */
export const ADD_ALL_LIMIT = 500;

/**
 * GET /api/permissions (GU-97d): a page of the catalogue, by module then key unless sorted. Sort: name,
 * key, module; filter: module; search: name, key, description. System-only keys are never listed.
 */
export async function listPermissionCatalog(state: CatalogState, signal?: AbortSignal): Promise<PaginatedData<PermissionDto>> {
  return (await apiFetch<PaginatedData<PermissionDto>>(catalogPath(state, state.page, PAGE_SIZE), { signal })).data;
}
/** The catalogue request for a view and page. */
function catalogPath(state: CatalogState, page: number, pageSize: number): string {
  const base = listPath('/api/permissions', { page, sort: state.sort, q: state.q }, pageSize);
  const filters = new URLSearchParams();
  if (state.module) {
    filters.set('filters[module]', state.module);
  }
  if (state.resource) {
    filters.set('filters[resource]', state.resource);
  }
  if (state.level !== undefined) {
    filters.set('filters[accessLevel]', String(state.level));
  }
  const text = filters.toString();
  return text ? `${base}&${text}` : base;
}
/** Every permission matching a view, fetched in pages of 100 (for "Add all matching" and the roll-ups). */
export async function listAllPermissions(state: CatalogState, signal?: AbortSignal): Promise<PermissionDto[]> {
  const items: PermissionDto[] = [];
  for (let page = 1; ; page++) {
    const data = (await apiFetch<PaginatedData<PermissionDto>>(catalogPath(state, page, CATALOG_FETCH_SIZE), { signal })).data;
    items.push(...data.items);
    if (page >= data.totalPages) {
      return items;
    }
  }
}
/** The permissions with these keys (names, ids), fetched with `multiValueFilters[key]` in chunks of 100. */
export async function listPermissionsByKeys(keys: string[], signal?: AbortSignal): Promise<PermissionDto[]> {
  const found: PermissionDto[] = [];
  for (let start = 0; start < keys.length; start += CATALOG_FETCH_SIZE) {
    const params = new URLSearchParams({ pageNumber: '1', pageSize: String(CATALOG_FETCH_SIZE) });
    for (const key of keys.slice(start, start + CATALOG_FETCH_SIZE)) {
      params.append('multiValueFilters[key]', key);
    }
    found.push(...(await apiFetch<PaginatedData<PermissionDto>>(`/api/permissions?${params}`, { signal })).data.items);
  }
  return found;
}
/** GET /api/permissions/resources: the catalogue's resources, sorted; of one module when given. */
export async function getPermissionResources(module?: string, signal?: AbortSignal): Promise<string[]> {
  const path = module ? `/api/permissions/resources?${new URLSearchParams({ module })}` : '/api/permissions/resources';
  return (await apiFetch<string[]>(path, { signal })).data;
}

/** GET /api/permissions/modules: the catalogue's modules, sorted. */
export async function getPermissionModules(signal?: AbortSignal): Promise<string[]> {
  return (await apiFetch<string[]>('/api/permissions/modules', { signal })).data;
}
