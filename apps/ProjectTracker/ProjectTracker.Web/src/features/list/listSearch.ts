import { z } from 'zod';
import { PAGE_SIZE } from '../../api/paging';
import { filterSearchShape, readFilters, writeFilters, type FilterValues, type ListFilter } from './listFilters';

/**
 * A list page's view, kept in the URL (`?page=2&sort=email%20desc&q=ali&status=2`) so a refresh, the
 * back button and a copied link show the same rows (GU-98). `page` starts at 1; `status` is the
 * enum number the API sends.
 */
export interface ListState {
  page: number;
  sort?: string;
  q?: string;
  status?: number;
  /** Rows per page asked for (GU-92B); undefined for the list's default. */
  pageSize?: number;
  /** The active column filters, by address parameter (GU-92B, see listFilters.ts). */
  filters?: FilterValues;
}

/** The page size a list uses unless the address asks for another (GU-92B). */
export const DEFAULT_PAGE_SIZE = PAGE_SIZE;

// The router parses query values as JSON, so `q=123` arrives as a number; keep it as text.
const text = (schema: z.ZodString) =>
  z.preprocess((value) => (typeof value === 'number' ? String(value) : value), schema.optional()).catch(undefined);

/**
 * The search params of a list route. Anything invalid is dropped, so a hand-edited or old link still
 * opens (on the defaults) instead of failing.
 */
export const listSearchSchema = z.object({
  page: z.coerce.number().int().min(1).optional().catch(undefined),
  sort: text(z.string().regex(/^[A-Za-z]{1,64}( (asc|desc))?$/)),
  q: text(z.string().trim().min(1).max(200)),
  status: z.coerce.number().int().min(0).max(99).optional().catch(undefined),
  // Any whole number: the API caps it at 100, and the list says so (GU-92B). Larger is a hand-edited link: dropped
  pageSize: z.coerce.number().int().min(1).max(1000).optional().catch(undefined),
});

/**
 * The search params of a list with column filters (GU-92B): the list's view plus one parameter per filter. When
 * a filter is named `status` (a Status column), it replaces the single-number `status` of older lists, so old
 * `?status=1` links open filtered on that status.
 */
export function listSearchSchemaFor<const F extends readonly ListFilter[]>(filters: F) {
  const base = filters.some((filter) => filter.param === 'status') ? listSearchSchema.omit({ status: true }) : listSearchSchema;
  return base.extend(filterSearchShape(filters));
}

export type ListSearch = z.infer<typeof listSearchSchema>;

/** Any list's validated search params: a list with a Status column filter carries `status` as text (GU-92B). */
export type ListSearchLike = Omit<ListSearch, 'status'> & { status?: unknown };

/** The view for validated search params, with the defaults filled in; `filters` are the list's column filters. */
export function toListState(search: ListSearchLike, filters: readonly ListFilter[] = []): ListState {
  const status = typeof search.status === 'number' ? search.status : undefined;
  const state: ListState = { page: search.page ?? 1, sort: search.sort, q: search.q, status, pageSize: search.pageSize };
  if (filters.length > 0) {
    state.filters = readFilters(filters, search as Record<string, unknown>);
    if (filters.some((filter) => filter.param === 'status')) {
      state.status = undefined;
    }
  }
  return state;
}

/** The search params for a view: defaults are left out so the URL stays short. */
export function toListSearch(state: ListState, filters: readonly ListFilter[] = []): ListSearch {
  const search: ListSearch = {
    page: state.page > 1 ? state.page : undefined,
    sort: state.sort || undefined,
    q: state.q?.trim() || undefined,
    status: state.status,
    pageSize: state.pageSize && state.pageSize !== DEFAULT_PAGE_SIZE ? state.pageSize : undefined,
  };
  return filters.length > 0 ? ({ ...search, ...writeFilters(filters, state.filters) } as ListSearch) : search;
}

export type SortDirection = 'asc' | 'desc';

/** `"email desc"` → `{ field: 'email', direction: 'desc' }`; undefined when not sorted. */
export function parseSort(sort: string | undefined): { field: string; direction: SortDirection } | undefined {
  if (!sort) {
    return undefined;
  }
  const [field = '', direction] = sort.split(' ');
  return { field, direction: direction === 'desc' ? 'desc' : 'asc' };
}

/** The sort after clicking a column header: ascending first, then it toggles. */
export function nextSort(current: string | undefined, field: string): string {
  const sorted = parseSort(current);
  return sorted?.field === field && sorted.direction === 'asc' ? `${field} desc` : field;
}

/**
 * Where to go when a page came back empty although the list has rows (a change emptied the last
 * page, or the link pointed past the end): the last page with rows. Undefined when nothing to do.
 */
export function pageBackTarget(page: { items: unknown[]; pageNumber: number; totalRecords: number }, pageSize: number) {
  if (page.items.length > 0 || page.pageNumber <= 1 || page.totalRecords === 0) {
    return undefined;
  }
  return lastPageWithRows(page.totalRecords, pageSize);
}

/** The last page that has rows (at least 1). */
export function lastPageWithRows(totalRecords: number, pageSize: number): number {
  return Math.max(1, Math.ceil(totalRecords / pageSize));
}
