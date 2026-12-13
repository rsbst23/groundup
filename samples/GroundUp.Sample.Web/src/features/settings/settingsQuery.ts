import { keepPreviousData, queryOptions } from '@tanstack/react-query';
import { getSettingChain, listSettingGroups, listSettings, type SettingsListView } from '../../api/settings';

/** Every settings query key starts with this; a write invalidates them all. The tab's scope is in the header, and a scope change resets the queries (GU-112). */
export const settingsKey = ['settings'] as const;

export function settingsPageQueryOptions(view: SettingsListView) {
  return queryOptions({
    queryKey: [...settingsKey, 'page', view] as const,
    queryFn: ({ signal }) => listSettings(view, signal),
    placeholderData: keepPreviousData,
  });
}

export const settingGroupsQueryOptions = queryOptions({
  queryKey: [...settingsKey, 'groups'] as const,
  queryFn: ({ signal }) => listSettingGroups(signal),
  staleTime: 60_000,
});

export function settingChainQueryOptions(key: string) {
  return queryOptions({
    queryKey: [...settingsKey, 'chain', key] as const,
    queryFn: ({ signal }) => getSettingChain(key, signal),
  });
}