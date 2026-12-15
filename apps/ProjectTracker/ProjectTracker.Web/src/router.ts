import type { QueryClient } from '@tanstack/react-query';
import { createRouter } from '@tanstack/react-router';
import { queryClient } from './queryClient';
import { rewriteInput, rewriteOutput } from './routing/addresses';
import { routeTree } from './routeTree.gen';

/** What every route can read from its context (loaders use the QueryClient). */
export interface RouterContext {
  queryClient: QueryClient;
}

export const router = createRouter({
  routeTree,
  context: { queryClient },
  defaultPreload: 'intent',
  // Loaders read through TanStack Query, which does its own caching.
  defaultPreloadStaleTime: 0,
  // The scope in the address reads /s/tenant:{id}/, not /s/tenant%3A{id}/ (GU-112)
  pathParamsAllowedCharacters: [':'],
  // GU-117: on an organization's own host its pages drop the slug (/projects/WEB); routes always have one
  rewrite: {
    input: ({ url }) => rewriteInput(url),
    output: ({ url }) => rewriteOutput(url),
  },
});

declare module '@tanstack/react-router' {
  interface Register {
    router: typeof router;
  }
}
