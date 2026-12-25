import type { QueryClient } from '@tanstack/react-query';
import { redirect } from '@tanstack/react-router';
import type { MeDto } from '../api/types';
import { signInHref } from '../features/session/returnTo';
import { sessionQueryOptions } from '../features/session/sessionQuery';

/**
 * For the `beforeLoad` of a page that needs a session (GU-167, design 3): the session when signed in.
 * Signed out, the person goes to the sign-in page, which starts the sign-in at once and comes back to
 * `location.href` (the page asked for), as Jira does.
 */
export async function requireSession(queryClient: QueryClient, location: { href: string }): Promise<MeDto> {
  const me = await queryClient.ensureQueryData(sessionQueryOptions());
  if (!me) {
    throw redirect({ href: signInHref(location.href), replace: true });
  }
  return me;
}
