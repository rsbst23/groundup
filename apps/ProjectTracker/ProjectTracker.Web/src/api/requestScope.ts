/**
 * The scope this browser tab works in (GU-112), as `{levelKey}:{scopeId}`: what its address resolved to
 * (GU-117). apiFetch sends it as `X-GroundUp-Scope`, so each tab works in its own scope with one
 * sign-in. A module variable: every tab is its own JavaScript context, so tabs never share it.
 * Null until the tab opens a scoped page; the API then uses the token's default.
 */
let current: string | null = null;
const listeners = new Set<() => void>();

export const SCOPE_HEADER = 'X-GroundUp-Scope';

const SCOPE_KEY = /^[A-Za-z0-9_-]+:[0-9A-Fa-f]{8}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{12}$/;

/** True for `{levelKey}:{scopeId}` with a GUID id, the shape the API accepts. */
export function isScopeKey(value: string): boolean {
  return SCOPE_KEY.test(value);
}

export function getRequestScope(): string | null {
  return current;
}

export function setRequestScope(scope: string | null): void {
  if (scope === current) {
    return;
  }
  current = scope;
  listeners.forEach((listener) => listener());
}

export function subscribeRequestScope(listener: () => void): () => void {
  listeners.add(listener);
  return () => listeners.delete(listener);
}

/**
 * Whether a call to `path` carries the scope: not `/auth/*` (signing in and out, refresh and set-scope
 * work on the token itself), except `GET /auth/me`, and not `/setup/*`. The API ignores the header
 * there too.
 */
export function scopeHeaderApplies(path: string): boolean {
  const pathname = path.split(/[?#]/, 1)[0] ?? path;
  // Resolving a new address must not depend on the scope the tab was in (GU-117); the API ignores it there too
  if (pathname === '/setup' || pathname.startsWith('/setup/') || pathname === '/api/scopes/resolve') {
    return false;
  }
  if (pathname === '/auth' || pathname.startsWith('/auth/')) {
    return pathname === '/auth/me';
  }
  return true;
}
