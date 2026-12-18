import { keepPreviousData, queryOptions } from '@tanstack/react-query';
import { ApiError } from '../../api/errors';
import { getIssue, listIssues, listScopePeople } from '../../api/issues';
import { PROJECT_LEVEL } from '../../routing/addresses';
import type { ListState } from '../list/listSearch';

/** Every issues query (GU-92). A create, change or delete invalidates all of them. */
export const issuesKey = ['issues'] as const;

/** One view of a project's issue list; each view is cached separately. */
export function issuesQueryOptions(projectId: string, state: ListState) {
  return queryOptions({
    queryKey: [...issuesKey, projectId, 'list', state] as const,
    queryFn: ({ signal }) => listIssues(projectId, state, signal),
    // Keep the current rows on screen while the next page loads
    placeholderData: keepPreviousData,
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

/** The people a project's issues can be assigned to, searched by name (D8). */
export function projectPeopleQueryOptions(projectId: string, search: string) {
  return queryOptions({
    queryKey: ['scope-people', PROJECT_LEVEL, projectId, search.trim()] as const,
    queryFn: ({ signal }) => listScopePeople({ levelKey: PROJECT_LEVEL, scopeId: projectId }, search, 20, signal),
    placeholderData: keepPreviousData,
  });
}
