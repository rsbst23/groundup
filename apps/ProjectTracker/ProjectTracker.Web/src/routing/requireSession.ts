import type { QueryClient } from '@tanstack/react-query';
import { redirect } from '@tanstack/react-router';
import type { MeDto } from '../api/types';
import { signInHref } from '../features/session/returnTo';
import { sessionQueryOptions } from '../features/session/sessionQuery';

/**
 * For the `beforeLoad` of a page that needs a session (GU-167, design 3): the session when signed in.
 * Signed out, the person goes to the sign-in page, which starts the sign-in at once and comes back to
 * `location.href` (the page asked for), as Jira does. `system`: System's pages, a System Admin's sign-in.
 */
export async function requireSession(
  queryClient: QueryClient,
  location: { href: string },
  options: { system?: boolean } = {},
): Promise<MeDto> {
  // Asked without the tab's scope: signed in or not is the same in every scope, and a scope the tab cannot open is
  // the page's to show, not a reason to sign in
  const me = await queryClient.ensureQueryData(sessionQueryOptions(null));
  if (!me) {
    throw redirect({ href: signInHref(location.href, options.system), replace: true });
  }
  return me;
}
