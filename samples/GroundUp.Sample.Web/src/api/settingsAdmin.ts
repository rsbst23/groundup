import type { ListState } from '../features/list/listSearch';
import { apiFetch } from './client';
import { PAGE_SIZE, type PaginatedData } from './paging';
import { segment, withQuery } from './query';
import type { SettingDefinitionDto, SettingDefinitionRequest, SettingGroupDto, SettingGroupRequest } from './types';

/** The definitions list's view: the list state, the group filter (a group key) and the data type. */
export interface DefinitionsListView extends ListState {
  group?: string;
  dataType?: number;
}

/**
 * GET /api/settings/definitions (GU-91): a page of every definition, hidden ones too. Sort: key, name,
 * group, dataType, displayOrder (default); filter: group, dataType; search: key and name.
 */
export async function listDefinitions(view: DefinitionsListView, signal?: AbortSignal): Promise<PaginatedData<SettingDefinitionDto>> {
  const path = withQuery('/api/settings/definitions', {
    pageNumber: Math.max(1, Math.floor(view.page)),
    pageSize: PAGE_SIZE,
    sortBy: view.sort || undefined,
    searchTerm: view.q?.trim() || undefined,
    'filters[group]': view.group,
    'filters[dataType]': view.dataType === undefined ? undefined : String(view.dataType),
  });
  return (await apiFetch<PaginatedData<SettingDefinitionDto>>(path, { signal })).data;
}

/** POST /api/settings/definitions (System Admins): 400 when the key is taken (409 CONFLICT if two saves race). */
export async function createDefinition(request: SettingDefinitionRequest): Promise<SettingDefinitionDto> {
  return (await apiFetch<SettingDefinitionDto>('/api/settings/definitions', { method: 'POST', body: request })).data;
}

/** PUT /api/settings/definitions/{id} (System Admins): the options and allowed levels are replaced. */
export async function updateDefinition(id: string, request: SettingDefinitionRequest): Promise<SettingDefinitionDto> {
  return (await apiFetch<SettingDefinitionDto>(`/api/settings/definitions/${segment(id)}`, { method: 'PUT', body: request })).data;
}

/** DELETE /api/settings/definitions/{id} (System Admins): its values at every scope go too. */
export async function deleteDefinition(id: string): Promise<void> {
  await apiFetch<unknown>(`/api/settings/definitions/${segment(id)}`, { method: 'DELETE' });
}

/** GET /api/settings/groups: a page of the groups. Sort: key, name, displayOrder (default); search: key and name. */
export async function listGroupsPage(view: ListState, signal?: AbortSignal): Promise<PaginatedData<SettingGroupDto>> {
  const path = withQuery('/api/settings/groups', {
    pageNumber: Math.max(1, Math.floor(view.page)),
    pageSize: PAGE_SIZE,
    sortBy: view.sort || undefined,
    searchTerm: view.q?.trim() || undefined,
  });
  return (await apiFetch<PaginatedData<SettingGroupDto>>(path, { signal })).data;
}

/** POST /api/settings/groups (System Admins): 400 when the key is taken. */
export async function createGroup(request: SettingGroupRequest): Promise<SettingGroupDto> {
  return (await apiFetch<SettingGroupDto>('/api/settings/groups', { method: 'POST', body: request })).data;
}

/** PUT /api/settings/groups/{id} (System Admins). */
export async function updateGroup(id: string, request: SettingGroupRequest): Promise<SettingGroupDto> {
  return (await apiFetch<SettingGroupDto>(`/api/settings/groups/${segment(id)}`, { method: 'PUT', body: request })).data;
}

/** DELETE /api/settings/groups/{id} (System Admins): its settings stay, in no group. */
export async function deleteGroup(id: string): Promise<void> {
  await apiFetch<unknown>(`/api/settings/groups/${segment(id)}`, { method: 'DELETE' });
}
