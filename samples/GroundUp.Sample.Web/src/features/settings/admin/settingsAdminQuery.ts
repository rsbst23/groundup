import { keepPreviousData, queryOptions, useMutation, useQueryClient } from '@tanstack/react-query';
import {
  createDefinition,
  createGroup,
  deleteDefinition,
  deleteGroup,
  listDefinitions,
  listGroupsPage,
  updateDefinition,
  updateGroup,
  type DefinitionsListView,
} from '../../../api/settingsAdmin';
import type { SettingDefinitionRequest, SettingGroupRequest } from '../../../api/types';
import type { ListState } from '../../list/listSearch';
import { settingsKey } from '../settingsQuery';

// Under the settings key: a change to a definition or a group reloads the settings pages too
export function definitionsPageQueryOptions(view: DefinitionsListView) {
  return queryOptions({
    queryKey: [...settingsKey, 'admin', 'definitions', view] as const,
    queryFn: ({ signal }) => listDefinitions(view, signal),
    placeholderData: keepPreviousData,
  });
}

export function groupsPageQueryOptions(view: ListState) {
  return queryOptions({
    queryKey: [...settingsKey, 'admin', 'groups', view] as const,
    queryFn: ({ signal }) => listGroupsPage(view, signal),
    placeholderData: keepPreviousData,
  });
}

/** Create, update and delete for definitions and groups; each success reloads every settings query. */
export function useSettingsAdminActions() {
  const queryClient = useQueryClient();
  const onSuccess = () => queryClient.invalidateQueries({ queryKey: settingsKey });
  return {
    saveDefinition: useMutation({
      mutationFn: ({ id, request }: { id?: string; request: SettingDefinitionRequest }) =>
        id ? updateDefinition(id, request) : createDefinition(request),
      onSuccess,
    }),
    deleteDefinition: useMutation({ mutationFn: (id: string) => deleteDefinition(id), onSuccess }),
    saveGroup: useMutation({
      mutationFn: ({ id, request }: { id?: string; request: SettingGroupRequest }) => (id ? updateGroup(id, request) : createGroup(request)),
      onSuccess,
    }),
    deleteGroup: useMutation({ mutationFn: (id: string) => deleteGroup(id), onSuccess }),
  };
}
