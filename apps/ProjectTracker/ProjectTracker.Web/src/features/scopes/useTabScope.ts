import { useLocation, useNavigate, useParams } from '@tanstack/react-router';
import type { MouseEvent } from 'react';
import { handlePlainClick, samePageIn } from './scopeHref';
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

/**
 * Props for a real link to the page being shown, in another scope (GU-112): `href` (Ctrl-click or
 * middle-click opens it in a new tab), and a plain click that moves this tab without a page load.
 * `onGo` runs before a plain click navigates (for example to close the picker).
 */
export function useScopeLink() {
  const pathname = useLocation({ select: (location) => location.pathname });
  const navigate = useNavigate();
  return (scope: string, onGo?: () => void) => {
    const href = samePageIn(pathname, scope);
    return {
      href,
      onClick: (event: MouseEvent<HTMLElement>) =>
        handlePlainClick(event, () => {
          onGo?.();
          void navigate({ href });
        }),
    };
  };
}

/** The `$scope` of the page being shown. Only for pages under `/s/$scope`. */
export function useScopeParam(): string {
  return useParams({ from: '/s/$scope' }).scope;
}
