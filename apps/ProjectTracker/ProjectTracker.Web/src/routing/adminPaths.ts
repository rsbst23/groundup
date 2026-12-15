import { useRouter, useRouterState } from '@tanstack/react-router';

/**
 * Paths between administration pages (GU-117). The same page lives at three prefixes
 * (`/{slug}/admin/…`, `/{slug}/projects/{KEY}/admin/…`, `/system/admin/…`), so pages link and navigate
 * relative to the current scope's `…/admin` instead of naming a route.
 */

/** The current scope's administration base (`/acme/admin`), from the address; null outside one. */
export function adminBase(pathname: string): string | null {
  const parts = pathname.split('/');
  const index = parts.indexOf('admin');
  return index > 0 ? parts.slice(0, index + 1).join('/') : null;
}

/** The address of an administration page (`roles/123`) in the current scope. */
export function useAdminPath(): (page: string) => string {
  const base = useRouterState({ select: (s) => adminBase(s.location.pathname) });
  return (page) => `${base ?? '/admin'}/${page.replace(/^\/+/, '')}`;
}

type Search = Record<string, unknown>;

/**
 * Navigates to an administration page of the current scope (`roles/123`), or, with no page, changes the
 * current page's search (its list view) in place.
 */
export function useAdminNavigate() {
  const router = useRouter();
  const path = useAdminPath();
  const pathname = useRouterState({ select: (s) => s.location.pathname });
  return (options: { page?: string; search?: Search; replace?: boolean }) =>
    router.navigate({
      to: (options.page === undefined ? pathname : path(options.page)) as never,
      search: (options.search ?? {}) as never,
      replace: options.replace,
    });
}

/** The current page's search parameters, as its route validated them (the match's, not the raw ones). */
export function usePageSearch<T>(): T {
  const search: unknown = useRouterState({ select: (s) => s.matches[s.matches.length - 1]?.search ?? {} });
  return search as T;
}
