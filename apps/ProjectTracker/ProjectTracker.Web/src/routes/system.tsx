import { createFileRoute, Outlet } from '@tanstack/react-router';
import { SystemAddressError } from '../features/scopes/AddressError';
import { enterScope, resolveAddressQueryOptions } from '../features/scopes/resolveAddress';
import { scopeKey } from '../features/scopes/scopeTree';
import { requireSession } from '../routing/requireSession';

/**
 * System administration (GU-117): `/system/…` on every host, for System Admins. System is resolved
 * through the API (404 for anyone else) and becomes the tab's scope. Signed out, straight to the sign-in and back
 * (GU-167, G5).
 */
export const Route = createFileRoute('/system')({
  beforeLoad: async ({ context, preload, location }) => {
    await requireSession(context.queryClient, location, { system: true });
    const system = await context.queryClient.ensureQueryData(resolveAddressQueryOptions({ kind: 'system' }));
    if (!preload) {
      await enterScope(context.queryClient, scopeKey(system.scope));
    }
    return { system };
  },
  component: Outlet,
  errorComponent: SystemAddressError,
});
