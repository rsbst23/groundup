import { queryOptions, useQuery, type QueryClient } from '@tanstack/react-query';
import { useSyncExternalStore } from 'react';
import { getMe, getMyTenants } from '../../api/auth';
import { clearCsrfToken } from '../../api/csrf';
import { getRequestScope, subscribeRequestScope } from '../../api/requestScope';

/** Every session query key starts with this, so one invalidation refreshes them all. */
export const sessionKey = ['session'] as const;

/** The `/auth/me` keys: one per scope (GU-112), `default` for the token's own. */
const meKey = [...sessionKey, 'me'] as const;

/**
 * GET /auth/me in `scope` (GU-112; null is the token's default, sent without the header). Null data
 * means signed out.
 */
export function sessionQueryOptions(scope: string | null = getRequestScope()) {
  return queryOptions({
    queryKey: [...meKey, scope ?? 'default'] as const,
    queryFn: ({ signal }) => getMe(signal, scope),
  });
}

/** GET /auth/me/tenants. Only fetched while signed in. */
export function myTenantsQueryOptions(signedIn: boolean) {
  return queryOptions({
    queryKey: [...sessionKey, 'tenants'] as const,
    queryFn: ({ signal }) => getMyTenants(signal),
    enabled: signedIn,
  });
}

/** The tab's scope (GU-112), re-rendering when it changes. Null until the tab opens a scoped page. */
export function useRequestScope(): string | null {
  return useSyncExternalStore(subscribeRequestScope, getRequestScope);
}

/** The session in the tab's scope, and the current tenant's name from the user's tenant list. */
export function useSession() {
  const session = useQuery(sessionQueryOptions(useRequestScope()));
  const me = session.data ?? null;
  const tenants = useQuery(myTenantsQueryOptions(me !== null));
  const currentTenant = me?.tenantId ? (tenants.data?.find((t) => t.id === me.tenantId) ?? null) : null;
  return {
    me,
    isLoading: session.isLoading,
    error: session.error,
    currentTenant,
    tenants: tenants.data ?? [],
    /** True while the list of organizations has not arrived yet (it is not empty then, just unknown). */
    tenantsLoading: me !== null && tenants.isPending,
  };
}

/**
 * Clears everything loaded but the session queries (reset to empty and refetched by the pages still
 * showing it, not only marked stale), so one tenant's or scope's data is never shown under another.
 */
export async function resetNonSessionQueries(queryClient: QueryClient): Promise<void> {
  await queryClient.resetQueries({ predicate: (query) => query.queryKey[0] !== sessionKey[0] });
}

/**
 * Call after anything that can change who is signed in or the current tenant (sign-in, set-tenant,
 * leave, logout). Everything else the app has loaded belonged to the old user or tenant, so it is
 * cleared. The CSRF token is tied to the user, so it is dropped too.
 */
export async function onSessionChanged(queryClient: QueryClient): Promise<void> {
  clearCsrfToken();
  await resetNonSessionQueries(queryClient);
  await queryClient.invalidateQueries({ queryKey: sessionKey });
}

/**
 * Call after a change to the session that keeps the user and the tenant (token refresh, a new
 * organization in the list): only the session queries are reloaded.
 */
export async function onSessionRefreshed(queryClient: QueryClient): Promise<void> {
  await queryClient.invalidateQueries({ queryKey: sessionKey });
}

/** Marks the session as signed out, in every scope, without another request (used when any call returns 401). */
export function markSignedOut(queryClient: QueryClient): void {
  queryClient.setQueriesData({ queryKey: meKey }, null);
}
