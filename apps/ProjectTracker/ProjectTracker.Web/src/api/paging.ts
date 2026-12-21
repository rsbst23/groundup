import { filterQuery, type FilterContext, type ListFilter } from '../features/list/listFilters';
import type { ListState } from '../features/list/listSearch';
import { withQuery } from './query';

/** The page size the admin pages use. */
export const PAGE_SIZE = 25;

/** A page of a list endpoint (the API's PaginatedData). `pageNumber` starts at 1. */
export interface PaginatedData<T> {
  items: T[];
  pageNumber: number;
  pageSize: number;
  totalRecords: number;
  totalPages: number;
}

/** `path?pageNumber=…&pageSize=…`. `page` starts at 1, as in the API. */
export function pagedPath(path: string, page: number, pageSize: number = PAGE_SIZE): string {
  return withQuery(path, { pageNumber: Math.max(1, Math.floor(page)), pageSize });
}

/** A list's column filters and what they need, for {@link listPath} (GU-92B). */
export interface ListPathFilters extends FilterContext {
  filters: readonly ListFilter[];
}

/**
 * A list view as the API's `FilterParams` query: paging (the address's page size when it asks for one, else
 * `pageSize`), `sortBy`, `searchTerm`, the status as `filters[status]` (GU-98) and the column filters
 * (GU-92B, see `filterQuery`). Fields a list does not allow are ignored by the API.
 */
export function listPath(path: string, state: ListState, pageSize: number = PAGE_SIZE, columns?: ListPathFilters): string {
  const query: Record<string, string | number | string[] | undefined> = {
    pageNumber: Math.max(1, Math.floor(state.page)),
    pageSize: state.pageSize ?? pageSize,
    sortBy: state.sort || undefined,
    searchTerm: state.q?.trim() || undefined,
    'filters[status]': state.status,
  };
  for (const [key, value] of filterQuery(columns?.filters ?? [], state.filters, columns)) {
    const current = query[key];
    query[key] = Array.isArray(current) ? [...current, value] : [value];
  }
  return withQuery(path, query);
}
