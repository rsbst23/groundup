import { keepPreviousData, queryOptions } from '@tanstack/react-query';
import { issueHistory } from '../../api/audit';
import { ApiError } from '../../api/errors';
import { getIssue, listAssignees, listIssues, listIssuesAcross, listScopePeople, listScopePeopleByIds } from '../../api/issues';
import type { PeopleSource } from '../list/ColumnFilter';
import { issueFilters } from './issueFilters';
import { myIssueFilters } from './myIssueFilters';
import { PROJECT_LEVEL } from '../../routing/addresses';
import type { ListState } from '../list/listSearch';

/** Every issues query (GU-92). A create, change or delete invalidates all of them. */
export const issuesKey = ['issues'] as const;

/** One view of a project's issue list; each view is cached separately. `userId` is the viewer, for the Me filter. */
export function issuesQueryOptions(projectId: string, state: ListState, userId?: string) {
  return queryOptions({
    queryKey: [...issuesKey, projectId, 'list', state, userId] as const,
    queryFn: ({ signal }) => listIssues(projectId, state, signal, { filters: issueFilters, userId }),
    // Keep the current rows on screen while the next page loads
    placeholderData: keepPreviousData,
  });
}

/**
 * One view of the viewer's issues across the organization's projects (GU-92D), under `issuesKey` so a create, change or
 * delete refreshes it. It waits for the viewer's id: without an assignee the API answers 400.
 */
export function myIssuesQueryOptions(organizationId: string, state: ListState, userId: string | undefined) {
  return queryOptions({
    queryKey: [...issuesKey, 'across', organizationId, state, userId] as const,
    queryFn: ({ signal }) => listIssuesAcross(state, userId ?? '', signal, { filters: myIssueFilters, userId }),
    enabled: userId !== undefined,
    placeholderData: keepPreviousData,
  });
}

/** How often an open History reloads: a change's line arrives when its event is delivered (GU-125). */
const HISTORY_REFRESH_MS = 2000;

/** An issue's History (GU-39), under `issuesKey` so a save refreshes it at once. */
export function issueHistoryQueryOptions(key: string) {
  return queryOptions({
    queryKey: [...issuesKey, 'history', key.toUpperCase()] as const,
    queryFn: ({ signal }) => issueHistory(key, signal),
    refetchInterval: HISTORY_REFRESH_MS,
  });
}

/** One issue by its key (in upper case, so `web-12` and `WEB-12` share the entry). */
export function issueQueryOptions(key: string) {
  return queryOptions({
    queryKey: [...issuesKey, 'one', key.toUpperCase()] as const,
    queryFn: ({ signal }) => getIssue(key, signal),
    // An issue that is gone or closed to the person answers 404 at once: no retries for that
    retry: (count, error) => !(error instanceof ApiError && error.status === 404) && count < 2,
  });
}

/**
 * The people an issue of the project in `areaId` (or without an area) can be assigned to, searched by name (D8, GU-40):
 * the project's members who could see it there.
 */
export function assigneesQueryOptions(projectId: string, areaId: string | null, search: string) {
  return queryOptions({
    queryKey: ['assignees', projectId, areaId, search.trim()] as const,
    queryFn: ({ signal }) => listAssignees(projectId, areaId, search, 20, signal),
    placeholderData: keepPreviousData,
  });
}

/** The Assignee filter's people (GU-92B): the project's members, searched by name, and named by id for the chips. */
export function projectPeopleSource(projectId: string): PeopleSource {
  return {
    search: (text) => ({
      // Its own key: the assignee picker caches the same request as a page, not a list
      queryKey: ['filter-people', PROJECT_LEVEL, projectId, text.trim()],
      queryFn: async ({ signal }) => (await listScopePeople({ levelKey: PROJECT_LEVEL, scopeId: projectId }, text, 20, signal)).items,
    }),
    names: (ids) => ({
      queryKey: ['filter-people', PROJECT_LEVEL, projectId, 'ids', [...ids].sort()],
      queryFn: ({ signal }) => listScopePeopleByIds({ levelKey: PROJECT_LEVEL, scopeId: projectId }, ids, signal),
    }),
  };
}
