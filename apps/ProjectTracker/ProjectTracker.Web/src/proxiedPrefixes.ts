/**
 * Path prefixes the dev server sends to the sample API, each as a whole segment (vite.config.ts anchors
 * them, so /healthcare is a page). App routes must never start with one (see routes.test.ts).
 * Add a prefix here when the app starts calling a new API path.
 */
export const proxiedPrefixes = ['/api', '/auth', '/setup', '/health', '/swagger'] as const;
