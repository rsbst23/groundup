import { proxiedPrefixes } from '../../proxiedPrefixes';

/** Query keys the sign-in callback adds; they are removed from the page a sign-in returns to. */
export const OUTCOME_KEYS = ['result', 'alreadyMember', 'error', 'idpError', 'next'] as const;

/** The longest page the app will return to after a sign-in. */
export const MAX_NEXT_LENGTH = 1000;

/** The API refuses a longer returnUrl (ReturnUrlRules.MaxLength). */
const MAX_RETURN_URL_LENGTH = 2048;

/** The page every sign-in returns to (GU-167): it handles the outcome, then goes on to `next`. */
export const SIGN_IN_PATH = '/sign-in';

interface LocationLike {
  pathname: string;
  search: string;
}

/**
 * True for a path in this app: a single leading '/', no backslash, at most 1000 characters, and not
 * an API path the dev server proxies (compared as a plain prefix, as Vite does, so '/authors' is refused).
 */
export function isAppPath(value: string): boolean {
  if (value.length === 0 || value.length > MAX_NEXT_LENGTH) {
    return false;
  }
  if (value[0] !== '/' || value[1] === '/' || value[1] === '\\' || value.includes('\\')) {
    return false;
  }
  return !proxiedPrefixes.some((prefix) => value.startsWith(prefix));
}

/**
 * The page to come back to after a sign-in: the path and query of `location` without the callback's
 * values. On the sign-in page itself it is that page's `next` (the page the person asked for); null
 * when there is none, or when the result is not an app path.
 */
export function pageToReturnTo(location: LocationLike): string | null {
  const params = new URLSearchParams(location.search);
  if (location.pathname === SIGN_IN_PATH) {
    const next = params.get('next');
    return next !== null && isAppPath(next) && !isSignInPage(next) ? next : null;
  }
  for (const key of OUTCOME_KEYS) {
    params.delete(key);
  }
  const query = params.toString();
  const page = query ? `${location.pathname}?${query}` : location.pathname;
  return isAppPath(page) ? page : null;
}

/**
 * The returnUrl sent when starting a sign-in: every sign-in lands on the sign-in page, which handles
 * the outcome and then continues to `next` (the page the user started from).
 */
export function buildReturnUrl(location: LocationLike): string {
  const page = pageToReturnTo(location);
  if (page === null) {
    return SIGN_IN_PATH;
  }
  const returnUrl = `${SIGN_IN_PATH}?next=${encodeURIComponent(page)}`;
  return returnUrl.length <= MAX_RETURN_URL_LENGTH ? returnUrl : SIGN_IN_PATH;
}

/**
 * The address that starts a sign-in at once and comes back to `next` (GU-167): what a page that needs
 * a session sends a signed-out person to. A `next` that is not an app path is left out. `system`: a System Admin's
 * sign-in, through the shared realm (System's pages, GU-117).
 */
export function signInHref(next: string, system = false): string {
  const params = new URLSearchParams();
  if (isAppPath(next) && !isSignInPage(next)) {
    params.set('next', next);
  }
  params.set('go', 'true');
  if (system) {
    params.set('system', 'true');
  }
  return `${SIGN_IN_PATH}?${params.toString()}`;
}

/** True for the sign-in page with any query, so it is never its own `next`. */
function isSignInPage(page: string): boolean {
  return page === SIGN_IN_PATH || page.startsWith(`${SIGN_IN_PATH}?`);
}
