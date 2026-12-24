/**
 * The organization this tab was last in (GU-166, design §8): its For you address, kept per tab (as the tab's scope is)
 * so System administration and Personal settings can offer Back to your work. sessionStorage is per origin, so an
 * address kept on one host never sends the tab to another.
 */
export const LAST_ORGANIZATION_KEY = 'pt-last-organization';

/** Keeps the address; a browser that keeps nothing simply has no Back to your work. */
export function rememberOrganization(forYouHref: string): void {
  try {
    window.sessionStorage.setItem(LAST_ORGANIZATION_KEY, forYouHref);
  } catch {
    // Nothing kept
  }
}

/** The kept address, or null; only an address in this app (`/…`, not `//host`) counts. */
export function lastOrganization(): string | null {
  try {
    return safeHref(window.sessionStorage.getItem(LAST_ORGANIZATION_KEY));
  } catch {
    return null;
  }
}

/** A kept value that is a path in this app, or null (a bad or foreign value is ignored). */
export function safeHref(value: string | null): string | null {
  return value !== null && value.startsWith('/') && !value.startsWith('//') ? value : null;
}
