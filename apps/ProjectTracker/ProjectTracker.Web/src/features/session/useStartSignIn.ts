import { useMutation } from '@tanstack/react-query';
import { login } from '../../api/auth';
import { buildReturnUrl } from './returnTo';

export type SignInRequest = { kind: 'login'; forceLogin?: boolean; system?: boolean; passwordSignIn?: boolean };

/**
 * Starts a sign-in: asks the API for the Keycloak address (with the return URL built
 * from the current page) and sends the whole page there. The mutation stays pending until the
 * page unloads, so buttons keep showing progress.
 */
export function useStartSignIn() {
  return useMutation({
    mutationFn: async (request: SignInRequest) => {
      const returnUrl = buildReturnUrl(window.location);
      // A new account is made on Keycloak's own Register page, reached from its sign-in page (GU-167)
      const { redirectUrl } = await login({ returnUrl, forceLogin: request.forceLogin, system: request.system, passwordSignIn: request.passwordSignIn });
      window.location.assign(redirectUrl);
      // Never settles: the page is navigating away
      await new Promise<never>(() => undefined);
    },
  });
}
