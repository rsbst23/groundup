import { useParams } from '@tanstack/react-router';
import { useRequestScope, useSession } from '../session/sessionQuery';
import { scopeKey } from './scopeTree';

/**
 * The scope links in this tab go to (GU-112): the tab's scope, else the session's default (the
 * token's), else null (signed out, or signed in with nowhere to be yet).
 */
export function useTabScope(): string | null {
  const scope = useRequestScope();
  const { me } = useSession();
  return scope ?? (me?.scope ? scopeKey(me.scope) : null);
}

/** The `$scope` of the page being shown. Only for pages under `/s/$scope`. */
export function useScopeParam(): string {
  return useParams({ from: '/s/$scope' }).scope;
}
