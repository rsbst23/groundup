import { createFileRoute, redirect } from '@tanstack/react-router';
import { HOST_ORGANIZATION, scopeHref } from '../routing/addresses';
import { resolveAddressQueryOptions } from '../features/scopes/resolveAddress';
import { sessionQueryOptions } from '../features/session/sessionQuery';

/**
 * The root (GU-117, G10). On an organization's own host: its For you page. Otherwise the session's
 * default scope (the token's, asked without a scope header): an organization's For you, a project's
 * issues, System's administration. Signed out, or with nowhere to be yet, the Session page.
 */
export const Route = createFileRoute('/')({
  beforeLoad: async ({ context }) => {
    const me = await context.queryClient.ensureQueryData(sessionQueryOptions(null));
    if (me) {
      // A host that names an organization opens it; the shared host answers 400 and goes on
      const host = await context.queryClient
        .ensureQueryData(resolveAddressQueryOptions({ kind: 'organization', tenant: null }))
        .catch(() => null);
      if (host) {
        throw redirect({ to: '/$org/for-you', params: { org: HOST_ORGANIZATION }, replace: true });
      }
    }
    const scope = me?.scope;
    const href =
      scope?.levelKey === 'system'
        ? '/system/admin/members'
        : scope
          ? scopeHref(scope, scope.chain, scope.levelKey === 'tenant' ? 'for-you' : 'issues')
          : null;
    throw redirect({ href: href ?? '/session', replace: true });
  },
});
