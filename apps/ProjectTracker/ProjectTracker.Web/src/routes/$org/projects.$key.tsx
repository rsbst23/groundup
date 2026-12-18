import { createFileRoute, Outlet, redirect } from '@tanstack/react-router';
import { HOST_ORGANIZATION, PROJECT_LEVEL } from '../../routing/addresses';
import { AddressError } from '../../features/scopes/AddressError';
import { enterScope, resolveAddressQueryOptions, withSegment } from '../../features/scopes/resolveAddress';
import { scopeKey } from '../../features/scopes/scopeTree';
import { sessionQueryOptions } from '../../features/session/sessionQuery';

/**
 * A project's pages (GU-117): `/{slug}/projects/{KEY}/…`. The key is resolved under the organization
 * (in any case; the address then shows the stored form) and the project becomes the tab's scope. A
 * project the person may not open answers as one that does not exist.
 */
export const Route = createFileRoute('/$org/projects/$key')({
  beforeLoad: async ({ params, context, preload, location }) => {
    const tenant = params.org === HOST_ORGANIZATION ? null : params.org;
    const project = await context.queryClient.ensureQueryData(
      resolveAddressQueryOptions({ kind: 'scope', tenant, level: PROJECT_LEVEL, key: params.key }),
    );
    const stored = project.scope.key ?? null;
    if (stored !== null && stored !== params.key) {
      throw redirect({ href: withSegment(location.href, 3, stored), replace: true });
    }
    if (!preload) {
      // The organization's session too: its permissions (creating projects, delegating) decide buttons on these pages,
      // which would otherwise show as refused until it loads. prefetchQuery never throws
      await Promise.all([
        enterScope(context.queryClient, scopeKey(project.scope)),
        context.queryClient.prefetchQuery(sessionQueryOptions(scopeKey(context.organization.scope))),
      ]);
    }
    return { project };
  },
  component: Outlet,
  errorComponent: AddressError,
});
