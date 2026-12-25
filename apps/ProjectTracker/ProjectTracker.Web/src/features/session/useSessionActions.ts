import { useMutation, useQueryClient } from '@tanstack/react-query';
import { useNavigate } from '@tanstack/react-router';
import { createOrganization, leaveTenant, logout, refreshSession, setScope, setTenant } from '../../api/auth';
import { setRequestScope } from '../../api/requestScope';
import { myTenantsQueryOptions, onSessionChanged, onSessionRefreshed, sessionQueryOptions } from './sessionQuery';
import { noteSignedOut, SIGNED_OUT_PAGE } from './signedOutNote';

/**
 * The signed-in actions. Each one that can change the user or the tenant calls onSessionChanged
 * (CSRF token dropped, everything loaded for the old tenant cleared, session reloaded); the others
 * only reload the session.
 */
export function useSessionActions() {
  const queryClient = useQueryClient();
  const navigate = useNavigate();
  const changed = () => onSessionChanged(queryClient);
  const refreshed = () => onSessionRefreshed(queryClient);
  return {
    /**
     * Makes the organization the token's default (needed after a sign-in that left it open), and
     * takes this tab to its For you page (GU-117).
     */
    switchTenant: useMutation({
      mutationFn: setTenant,
      onSuccess: async (_, tenantId) => {
        setRequestScope(null);
        await changed();
        const tenants = await queryClient.ensureQueryData(myTenantsQueryOptions(true));
        const slug = tenants.find((t) => t.id === tenantId)?.slug;
        await navigate(slug ? { to: '/$org/for-you', params: { org: slug } } : { to: '/' });
      },
    }),
    /**
     * POST /auth/set-scope (GU-112): makes a scope the token's default, where new tabs and the root
     * open. This tab is already there, and other tabs keep their own scope.
     */
    makeDefault: useMutation({ mutationFn: setScope, onSuccess: refreshed }),
    // Same user and tenant, new token times
    refresh: useMutation({ mutationFn: refreshSession, onSuccess: refreshed }),
    // The session stays where it is; the list of organizations changes
    createOrganization: useMutation({ mutationFn: createOrganization, onSuccess: refreshed }),
    leave: useMutation({
      mutationFn: leaveTenant,
      onSuccess: async (_, tenantId) => {
        // Leaving the organization this tab works in: the tab goes back to the token's default
        if (queryClient.getQueryData(sessionQueryOptions().queryKey)?.tenantId === tenantId) {
          setRequestScope(null);
        }
        await changed();
      },
    }),
    /**
     * Clears the app's cookies. Keycloak's session stays, so the next sign-in may not ask for a password. The tab
     * shows the sign-in page's "You are signed out." (GU-167).
     */
    signOut: useMutation({
      mutationFn: logout,
      onSuccess: async () => {
        setRequestScope(null);
        await changed();
        await navigate({ href: SIGNED_OUT_PAGE, replace: true });
      },
    }),
    /**
     * Clears the app's cookies, then ends the Keycloak session too; Keycloak returns to the root, which finds the
     * signed-out note and shows "You are signed out." instead of a new sign-in (GU-167, design 5).
     */
    signOutEverywhere: useMutation({
      mutationFn: async () => {
        const { logoutUrl } = await logout();
        noteSignedOut();
        window.location.assign(logoutUrl);
        await new Promise<never>(() => undefined);
      },
    }),
  };
}
