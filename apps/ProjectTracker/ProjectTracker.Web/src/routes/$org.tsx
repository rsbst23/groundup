import { createFileRoute, Outlet, redirect } from '@tanstack/react-router';
import { HOST_ORGANIZATION, setHostSlug } from '../routing/addresses';
import { AddressError } from '../features/scopes/AddressError';
import { enterScope, resolveAddressQueryOptions, withSegment } from '../features/scopes/resolveAddress';
import { scopeKey } from '../features/scopes/scopeTree';
import { requireSession } from '../routing/requireSession';

/**
 * An organization's pages (GU-117): `/{slug}/…` on the shared host, `/…` on the organization's own
 * host (the router's rewrite puts `-` here). The slug is resolved to the organization; outside a
 * project the organization becomes the tab's scope (a project's route enters its own). A slug in
 * another case is replaced by the stored one. Signed out, straight to the sign-in and back (GU-167).
 */
export const Route = createFileRoute('/$org')({
  beforeLoad: async ({ params, context, preload, location }) => {
    await requireSession(context.queryClient, location);
    const tenant = params.org === HOST_ORGANIZATION ? null : params.org;
    const organization = await context.queryClient.ensureQueryData(
      resolveAddressQueryOptions({ kind: 'organization', tenant }),
    );
    const slug = organization.scope.key ?? null;
    if (tenant === null) {
      setHostSlug(slug);
    } else if (slug !== null && slug !== tenant) {
      throw redirect({ href: withSegment(location.href, 1, slug), replace: true });
    }

    // Hovering a link preloads it: that must not move the tab
    // A project's pages, and an issue's (GU-92), enter the project themselves
    const [, , page, key] = location.pathname.split('/');
    const inProject = (page === 'projects' || page === 'browse') && Boolean(key);
    if (!preload && !inProject) {
      await enterScope(context.queryClient, scopeKey(organization.scope));
    }
    return { organization };
  },
  component: Outlet,
  errorComponent: AddressError,
});
