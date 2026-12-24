import pageWords from './pageWords.json';

/**
 * Jira-style addresses (GU-117). Every page of an organization lives under `/{slug}/…` and every
 * page of a project under `/{slug}/projects/{KEY}/…`. On an organization's own host
 * (`acme.example.com`) its pages drop the slug: `/projects/WEB`. One route tree serves both: the
 * router's rewrite puts the placeholder segment {@link HOST_ORGANIZATION} where the slug would be,
 * and takes it out again for the address bar.
 */

/** The `$org` segment that means "the organization this host names" (resolved without a slug). */
export const HOST_ORGANIZATION = '-';

/** An organization's page words: on its own host they come first in the address (`/projects/WEB`). */
export const HOST_PAGE_WORDS: readonly string[] = pageWords.hostPages;

/** The pages outside any organization (`/session`, `/system/…`). */
export const TOP_LEVEL_WORDS: readonly string[] = pageWords.topLevel;

/** The level whose scopes are projects. */
export const PROJECT_LEVEL = 'project';

let hostSlug: string | null = null;

/** The slug of the organization this host names, once known (the first address resolved without a slug). */
export function getHostSlug(): string | null {
  return hostSlug;
}

/** Records the host's organization, so links to it drop the slug (the router's output rewrite). */
export function setHostSlug(slug: string | null): void {
  hostSlug = slug;
}

function firstSegment(pathname: string): string {
  return pathname.split('/')[1] ?? '';
}

/**
 * Address to route: an address that starts with a page word (`/projects/WEB`) is the host's
 * organization, so the placeholder is put in front (`/-/projects/WEB`). Undefined: unchanged.
 */
export function rewriteInput(url: URL): URL | undefined {
  if (!HOST_PAGE_WORDS.includes(firstSegment(url.pathname))) {
    return undefined;
  }
  const rewritten = new URL(url.href);
  rewritten.pathname = `/${HOST_ORGANIZATION}${url.pathname}`;
  return rewritten;
}

/**
 * Route to address: the placeholder, or the host organization's own slug, comes out
 * (`/-/projects/WEB` and `/acme/projects/WEB` on acme's host both show as `/projects/WEB`).
 * Undefined: unchanged.
 */
export function rewriteOutput(url: URL): URL | undefined {
  const segment = firstSegment(url.pathname);
  if (segment !== HOST_ORGANIZATION && (hostSlug === null || segment !== hostSlug)) {
    return undefined;
  }
  const rest = url.pathname.slice(segment.length + 1);
  const rewritten = new URL(url.href);
  // The organization itself (`/-`) shows its For you page
  rewritten.pathname = rest === '' || rest === '/' ? '/for-you' : rest;
  return rewritten;
}

/**
 * A route path with the host's placeholder replaced by the host organization's slug
 * (`/-/projects/WEB` on acme's host is `/acme/projects/WEB`), so the current route and a link's
 * route compare equal however the address was written. Unchanged when the host's slug is unknown.
 */
export function canonicalPathname(pathname: string): string {
  if (firstSegment(pathname) !== HOST_ORGANIZATION || hostSlug === null) {
    return pathname;
  }
  return `/${hostSlug}${pathname.slice(HOST_ORGANIZATION.length + 1)}`;
}
/** What a link needs to know about a scope: its level and key. */
export interface AddressableScope {
  levelKey: string;
  key?: string | null;
}

/**
 * The address of a scope's page: `/system/{page}`, `/{slug}/{page}`, `/{slug}/projects/{KEY}/{page}`.
 * `chain` is the scopes above it, most specific first (the project's organization comes first).
 * Null when a key it needs is missing (a level without keys has no address).
 */
export function scopeHref(scope: AddressableScope, chain: readonly AddressableScope[], page = ''): string | null {
  const prefix = scopePrefix(scope, chain);
  if (prefix === null) {
    return null;
  }
  const rest = page.replace(/^\/+/, '');
  return rest ? `${prefix}/${rest}` : prefix;
}

function scopePrefix(scope: AddressableScope, chain: readonly AddressableScope[]): string | null {
  if (scope.levelKey === 'system') {
    return '/system';
  }
  if (!scope.key) {
    return null;
  }
  if (scope.levelKey === 'tenant') {
    return `/${scope.key}`;
  }
  if (scope.levelKey === PROJECT_LEVEL) {
    const organization = chain.find((s) => s.levelKey === 'tenant');
    return organization?.key ? `/${organization.key}/projects/${scope.key}` : null;
  }
  return null;
}
