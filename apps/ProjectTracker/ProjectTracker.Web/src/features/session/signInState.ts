import { z } from 'zod';
import { isCallbackLanding, sessionSearchSchema } from './sessionSearch';

// The router parses `true` in the query string to a boolean; accept the string form too.
const flag = z
  .preprocess((value) => (value === true || value === 'true' ? true : undefined), z.literal(true).optional())
  .catch(undefined);

/**
 * The sign-in page's query (GU-167, design 4): the outcome the sign-in callback adds, plus `go` (start the
 * sign-in at once, sent by a page that needs a session; with `system`, a System Admin's) and `signedOut` (sent by the
 * root after a sign-out).
 */
export const signInSearchSchema = sessionSearchSchema.extend({ go: flag, system: flag, signedOut: flag });

export type SignInSearch = z.infer<typeof signInSearchSchema>;

/**
 * What the sign-in page does:
 * - `outcome`: a sign-in just happened or failed; handle it (go on, open the picker, or show the error).
 * - `go`: start the sign-in at once.
 * - `home`: signed in with nothing to handle; go to the root.
 * - `signedOut`: show "You are signed out." and the sign-in buttons (after a sign-out, or opened by hand).
 *
 * An error never starts a sign-in by itself, so a failing sign-in cannot loop.
 */
export type SignInState = 'outcome' | 'go' | 'home' | 'signedOut';

export function signInState(search: SignInSearch, signedIn: boolean): SignInState {
  if (isCallbackLanding(search)) {
    return 'outcome';
  }
  if (signedIn) {
    return 'home';
  }
  return search.go && !search.signedOut ? 'go' : 'signedOut';
}
