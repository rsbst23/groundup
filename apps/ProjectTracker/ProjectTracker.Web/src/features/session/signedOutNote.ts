import { signInHref } from './returnTo';

/**
 * The note a sign-out leaves in this tab (GU-167, design 5). Keycloak's sign-out returns to the root, which
 * would start a new sign-in at once; with the note the root shows "You are signed out." instead. It is per
 * tab (sessionStorage), and read once.
 */
export const SIGNED_OUT_KEY = 'pt-signed-out';

/** Leaves the note; a browser that keeps nothing simply goes on to Keycloak's sign-in page. */
export function noteSignedOut(): void {
  try {
    window.sessionStorage.setItem(SIGNED_OUT_KEY, '1');
  } catch {
    // Nothing kept
  }
}

/** The sign-in page's "You are signed out." */
export const SIGNED_OUT_PAGE = '/sign-in?signedOut=true';

/** True when the note was there; it is removed, so only the first page after the sign-out sees it. */
export function takeSignedOutNote(): boolean {
  try {
    const noted = window.sessionStorage.getItem(SIGNED_OUT_KEY) === '1';
    window.sessionStorage.removeItem(SIGNED_OUT_KEY);
    return noted;
  } catch {
    return false;
  }
}

/** Where the root sends a signed-out person: after a sign-out, "You are signed out."; otherwise straight to the sign-in. */
export function signedOutLanding(noted: boolean): string {
  return noted ? SIGNED_OUT_PAGE : signInHref('/');
}
