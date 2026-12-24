import { keepPreviousData, queryOptions } from '@tanstack/react-query';
import { ApiError } from '../../api/errors';
import { listProjects } from '../../api/projects';
import { ISSUE_KEY_PATTERN } from '../issues/issueSearch';
import { projectsKey } from '../shell/projectsQuery';
import { QUICK_SEARCH_DEBOUNCE_MS, SEARCH_LIMIT, SEARCH_STALE_MS } from './searchConstants';

/**
 * How long to wait before searching `text` (Q4): a text that is an issue key (`WEB-12`) is searched at once, other
 * text after a short pause. The text is trimmed first.
 */
export function searchDelay(text: string): number {
  return ISSUE_KEY_PATTERN.test(text.trim()) ? 0 : QUICK_SEARCH_DEBOUNCE_MS;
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
