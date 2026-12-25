import { keepPreviousData, queryOptions } from '@tanstack/react-query';
import { ApiError } from '../../api/errors';
import { searchIssues } from '../../api/issues';
import { listProjects } from '../../api/projects';
import { ISSUE_KEY_PATTERN } from '../issues/issueSearch';
import { issuesKey } from '../issues/issuesQuery';
import type { ListState } from '../list/listSearch';
import { projectsKey } from '../shell/projectsQuery';
import { QUICK_SEARCH_DEBOUNCE_MS, SEARCH_LIMIT, SEARCH_STALE_MS } from './searchConstants';

/**
 * How long to wait before searching `text` (Q4): a text that is an issue key (`WEB-12`) is searched at once, other
 * text after a short pause. The text is trimmed first.
 */
export function searchDelay(text: string): number {
  return ISSUE_KEY_PATTERN.test(text.trim()) ? 0 : QUICK_SEARCH_DEBOUNCE_MS;
}

/** The issues `text` finds in every project the person may read (Requirement 3.2): one small page, newest update first. */
export function issueSearchQueryOptions(organizationId: string, text: string) {
  const term = text.trim();
  return queryOptions({
    // Under the issues' key, so a create, change or delete of an issue refreshes it; the organization is in the key (Q9)
    queryKey: [...issuesKey, 'search', organizationId, term] as const,
    queryFn: ({ signal }) => searchIssues({ page: 1, pageSize: SEARCH_LIMIT, q: term }, signal),
    enabled: term !== '',
    staleTime: SEARCH_STALE_MS,
    placeholderData: keepPreviousData,
    retry: (count, error) => !(error instanceof ApiError && error.status >= 400 && error.status < 500) && count < 2,
  });
}

/**
 * One view of the Search results page (Requirement 7): the issues the text `state.q` finds, paged and sorted as the list
 * table asks. Under the issues' key, with the organization in it.
 */
export function issueResultsQueryOptions(organizationId: string, state: ListState) {
  const term = state.q?.trim() ?? '';
  return queryOptions({
    queryKey: [...issuesKey, 'search-page', organizationId, { ...state, q: term }] as const,
    queryFn: ({ signal }) => searchIssues({ ...state, q: term }, signal),
    enabled: term !== '',
    placeholderData: keepPreviousData,
    retry: (count, error) => !(error instanceof ApiError && error.status >= 400 && error.status < 500) && count < 2,
  });
}

/** The projects `text` finds in the organization, by name or key (Requirement 3.3): one small page. */
export function projectSearchQueryOptions(organizationId: string, text: string) {
  const term = text.trim();
  return queryOptions({
    // Under the projects' key, so a create, change or delete of a project refreshes it; the organization is in the key (Q9)
    queryKey: [...projectsKey, 'search', organizationId, term] as const,
    queryFn: ({ signal }) => listProjects(1, SEARCH_LIMIT, term, signal),
    enabled: term !== '',
    staleTime: SEARCH_STALE_MS,
    // The old rows stay while the next ones load
    placeholderData: keepPreviousData,
    retry: (count, error) => !(error instanceof ApiError && error.status >= 400 && error.status < 500) && count < 2,
  });
}
