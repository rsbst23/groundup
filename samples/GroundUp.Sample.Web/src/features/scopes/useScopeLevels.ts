import { queryOptions, useQuery } from '@tanstack/react-query';
import { getScopeLevels } from '../../api/scopes';

/** GET /api/scopes/levels. The levels change only with a deploy, so they are kept for the session. */
export const scopeLevelsQueryOptions = queryOptions({
  queryKey: ['scopes', 'levels'] as const,
  queryFn: ({ signal }) => getScopeLevels(signal),
  staleTime: Infinity,
});

/** The registered levels; empty while loading. */
export function useScopeLevels() {
  return useQuery(scopeLevelsQueryOptions).data ?? [];
}
