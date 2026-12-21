import { useEffect } from 'react';
import type { ListFilter } from './listFilters';
import { DEFAULT_PAGE_SIZE, pageBackTarget, toListSearch, toListState, type ListSearch, type ListSearchLike, type ListState } from './listSearch';

/** A list page's view and how to change it. */
export interface ListView {
  state: ListState;
  change: (state: ListState, options?: { replace?: boolean }) => void;
}

/**
 * The view from the route's validated search params, and a `change` that writes it back to the URL.
 * `go` is the route's navigate: `(search, replace) => navigate({ search, replace })`. `filters` are the list's
 * column filters (GU-92B), the same ones its route's schema was built from.
 */
export function useListView(
  search: ListSearchLike,
  go: (search: ListSearch, replace: boolean) => void,
  filters: readonly ListFilter[] = [],
): ListView {
  return {
    state: toListState(search, filters),
    change: (state, options) => go(toListSearch(state, filters), options?.replace ?? false),
  };
}

/**
 * Moves to the last page with rows when the shown page came back empty although the list has rows:
 * a change emptied the last page, or a link or a tenant switch pointed past the end. Only real data
 * counts, not the previous page kept on screen while the next one loads.
 */
export function usePageBack(
  data: { items: unknown[]; pageNumber: number; pageSize?: number; totalRecords: number } | undefined,
  isPlaceholderData: boolean,
  view: ListView,
) {
  // The page size in force: the response's (the API may have capped what the address asked for)
  const pageSize = data?.pageSize ?? view.state.pageSize ?? DEFAULT_PAGE_SIZE;
  const target = data && !isPlaceholderData ? pageBackTarget(data, pageSize) : undefined;
  const { state, change } = view;
  useEffect(() => {
    if (target !== undefined && target !== state.page) {
      change({ ...state, page: target }, { replace: true });
    }
    // Runs when the target changes; state and change are rebuilt on every render
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [target]);
}
