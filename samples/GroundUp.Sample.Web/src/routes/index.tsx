import { createFileRoute, redirect } from '@tanstack/react-router';
import { getRequestScope } from '../api/requestScope';
import { scopeKey } from '../features/scopes/scopeTree';
import { sessionQueryOptions } from '../features/session/sessionQuery';

/**
 * The root (GU-112): the tab's scope when it has one, else the session's default scope (the token's,
 * asked without a scope header); signed out, or with nowhere to be yet, the Session page.
 */
export const Route = createFileRoute('/')({
  beforeLoad: async ({ context }) => {
    const tabScope = getRequestScope();
    if (tabScope) {
      throw redirect({ to: '/s/$scope', params: { scope: tabScope }, replace: true });
    }
    const me = await context.queryClient.ensureQueryData(sessionQueryOptions(null));
    if (me?.scope) {
      throw redirect({ to: '/s/$scope', params: { scope: scopeKey(me.scope) }, replace: true });
    }
    throw redirect({ to: '/session', replace: true });
  },
});
