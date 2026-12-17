import { queryOptions, type QueryClient } from '@tanstack/react-query';
import { resolveScope, type ScopeAddress } from '../../api/scopes';
import { getRequestScope, setRequestScope } from '../../api/requestScope';
import { resetNonSessionQueries, sessionKey, sessionQueryOptions } from '../session/sessionQuery';

/**
 * The scope an address names (GU-117), cached for the session: a slug never changes and a project's old key still finds the project (GU-113; a changed key shows once this cache is refreshed), and the answer
 * depends on who is signed in, so it lives under the session's key and is refreshed with it on
 * sign-in, sign-out and organization switch. A lost permission still shows: the session load in the
 * scope, and every API call there, refuse as before (design §12, G4).
 */
export function resolveAddressQueryOptions(address: ScopeAddress) {
  return queryOptions({
    queryKey: [...sessionKey, 'resolve', address] as const,
    queryFn: ({ signal }) => resolveScope(address, signal),
    staleTime: Infinity,
    retry: false,
  });
}

/**
 * Makes `scope` (`{levelKey}:{scopeId}`) the tab's scope, as the old `/s/{scope}` addresses did (GU-112): what was loaded for
 * the old scope is cleared, then the session is loaded in the new one, which also checks the user
 * may open it. On a refusal the tab goes back to the token's default.
 */
export async function enterScope(queryClient: QueryClient, scope: string): Promise<void> {
  if (getRequestScope() !== scope) {
    setRequestScope(scope);
    await resetNonSessionQueries(queryClient);
  }
  try {
    await queryClient.ensureQueryData(sessionQueryOptions(scope));
  } catch (error) {
    setRequestScope(null);
    throw error;
  }
}

/** Forgets every address answered so far in this session (a project's key changed): they resolve again when next needed. */
export function resetResolvedAddresses(queryClient: QueryClient): void {
  queryClient.removeQueries({ queryKey: [...sessionKey, 'resolve'] });
}

/** The address with one path segment replaced (a key in another case by its stored form). */
export function withSegment(pathname: string, index: number, value: string): string {
  const parts = pathname.split('/');
  parts[index] = value;
  return parts.join('/');
}
