import { infiniteQueryOptions, keepPreviousData, queryOptions, useMutation, useQueryClient } from '@tanstack/react-query';
import { getSettingChain, listSettingChildren, listSettingGroups, listSettings, setSetting, type SettingsListView } from '../../api/settings';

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

/** The children page size in the tree. */
export const CHILDREN_PAGE_SIZE = 20;

/** A scope's children at one level, a page at a time (Show more). */
export function settingChildrenQueryOptions(
  key: string,
  parentLevelKey: string,
  parentScopeId: string,
  levelKey: string,
  q: string | undefined,
  overridesOnly: boolean,
) {
  return infiniteQueryOptions({
    queryKey: [...settingsKey, 'children', key, parentLevelKey, parentScopeId, levelKey, q ?? '', overridesOnly] as const,
    queryFn: ({ pageParam, signal }) =>
      listSettingChildren(key, { levelKey: parentLevelKey, scopeId: parentScopeId }, levelKey, { page: pageParam, pageSize: CHILDREN_PAGE_SIZE, q, overridesOnly }, signal),
    initialPageParam: 1,
    getNextPageParam: (last) => (last.pageNumber < last.totalPages ? last.pageNumber + 1 : undefined),
  });
}

/** Sets or clears a value at a scope; every settings query reloads (an inherited value may change below). */
export function useSaveSetting() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (request: { key: string; value: string; levelId: string; scopeId: string }) =>
      setSetting(request.key, request.value, request.levelId, request.scopeId),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: settingsKey }),
  });
}
