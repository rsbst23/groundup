import { useRouterState } from '@tanstack/react-router';
import type { ResolvedScopeDto } from '../../api/types';

/** The scopes the shell shows (GU-117): what the address resolved to, when it names them. */
export interface ShellScopes {
  /** The organization of an `/{slug}/…` address (the host's on its own host). */
  organization: ResolvedScopeDto | null;
  /** The project of an `/{slug}/projects/{KEY}/…` address. */
  project: ResolvedScopeDto | null;
  /** Whether the address is a System page (`/system/…`). */
  inSystem: boolean;
}

/** Reads the scopes the layout routes resolved (their route context), so the shell needs no calls of its own. */
export function useShellScopes(): ShellScopes {
  return useRouterState({
    select: (state) => {
      let organization: ResolvedScopeDto | null = null;
      let project: ResolvedScopeDto | null = null;
      let inSystem = false;
      for (const match of state.matches) {
        const context = match.context as { organization?: ResolvedScopeDto; project?: ResolvedScopeDto };
        if (match.routeId === '/$org' && context.organization) {
          organization = context.organization;
        } else if (match.routeId === '/$org/projects/$key' && context.project) {
          project = context.project;
        } else if (match.routeId === '/system') {
          inSystem = true;
        }
      }
      return { organization, project, inSystem };
    },
  });
}

/** Whether the current address is one of the new ones (GU-117), which use the new shell. */
export function useIsNewAddress(): boolean {
  return useRouterState({
    select: (state) => state.matches.some((m) => m.routeId === '/$org' || m.routeId === '/system'),
  });
}
