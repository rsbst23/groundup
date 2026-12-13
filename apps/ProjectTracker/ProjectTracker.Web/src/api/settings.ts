import type { ListState } from '../features/list/listSearch';
import { apiFetch } from './client';
import { PAGE_SIZE, type PaginatedData } from './paging';
import { segment, withQuery } from './query';
import type { ResolvedSettingDto, SettingChainDto, SettingGroupDto, SettingNodeDto, SettingValueDto } from './types';

/** A settings list view: the list state and the group filter (a group key). */
export interface SettingsListView extends ListState {
  group?: string;
}

/**
 * GET /api/settings (GU-91): a page of the visible settings resolved for the tab's scope. Sort: key,
 * name, group, displayOrder (default); filter: group; search: key and name.
 */
export async function listSettings(view: SettingsListView, signal?: AbortSignal): Promise<PaginatedData<ResolvedSettingDto>> {
  const path = withQuery('/api/settings', {
    pageNumber: Math.max(1, Math.floor(view.page)),
    pageSize: PAGE_SIZE,
    sortBy: view.sort || undefined,
    searchTerm: view.q?.trim() || undefined,
    'filters[group]': view.group,
  });
  return (await apiFetch<PaginatedData<ResolvedSettingDto>>(path, { signal })).data;
}

/** GET /api/settings/groups: the groups by display order (the group filter's choices; a few). */
export async function listSettingGroups(signal?: AbortSignal): Promise<SettingGroupDto[]> {
  const path = withQuery('/api/settings/groups', { pageNumber: 1, pageSize: 100 });
  return (await apiFetch<PaginatedData<SettingGroupDto>>(path, { signal })).data.items;
}

/** GET /api/settings/{key}/values: the setting along the tab's chain, System first. */
export async function getSettingChain(key: string, signal?: AbortSignal): Promise<SettingChainDto> {
  return (await apiFetch<SettingChainDto>(`/api/settings/${segment(key)}/values`, { signal })).data;
}

/** GET /api/settings/{key}/values/children: a page of a scope's children at one level. */
export async function listSettingChildren(
  key: string,
  parent: { levelKey: string; scopeId: string },
  levelKey: string,
  options: { page: number; pageSize?: number; q?: string; overridesOnly?: boolean },
  signal?: AbortSignal,
): Promise<PaginatedData<SettingNodeDto>> {
  const path = withQuery(`/api/settings/${segment(key)}/values/children`, {
    parentLevel: parent.levelKey,
    parentScopeId: parent.scopeId,
    level: levelKey,
    pageNumber: Math.max(1, Math.floor(options.page)),
    pageSize: options.pageSize ?? PAGE_SIZE,
    searchTerm: options.q?.trim() || undefined,
    overridesOnly: options.overridesOnly ? 'true' : undefined,
  });
  return (await apiFetch<PaginatedData<SettingNodeDto>>(path, { signal })).data;
}

/** PUT /api/settings/{key}: sets the value at a scope; an empty value clears it (the scope inherits). */
export async function setSetting(key: string, value: string, levelId: string, scopeId: string): Promise<SettingValueDto | null> {
  return (await apiFetch<SettingValueDto | null>(`/api/settings/${segment(key)}`, {
    method: 'PUT',
    body: { value, levelId, scopeId },
  })).data;
}