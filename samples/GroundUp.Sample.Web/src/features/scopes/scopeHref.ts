import type { MouseEvent } from 'react';

/** The pages under /s/{scope}/ that exist in every scope; anything below them belongs to one scope. */
const SCOPED_PAGES = new Set(['members', 'invitations', 'join-links', 'roles', 'policies', 'settings', 'data', 'system-members']);

/**
 * The address of the page being shown, in another scope (GU-112): the same page, or its list for a
 * detail page (a role, a policy, a member's permissions), whose id belongs to the old scope. The list's
 * view (page, search) is left behind too. A setting's page keeps its key. Outside a scoped page, the scope's home.
 */
export function samePageIn(pathname: string, scope: string): string {
  const parts = pathname.split('/').filter((part) => part.length > 0);
  const page = parts[0] === 's' && parts.length >= 3 ? parts[2]! : null;
  // A setting's key (or the settings admin) is the same in every scope, so its page is kept (GU-91)
  if (page === 'settings' && parts.length === 4) {
    return `/s/${scope}/settings/${parts[3]}`;
  }
  return page !== null && SCOPED_PAGES.has(page) ? `/s/${scope}/${page}` : `/s/${scope}`;
}

/**
 * For a real link (`href`, so Ctrl-click and middle-click open a new tab): a plain left click is
 * handled by the app instead of a page load. Returns true when it handled the click.
 */
export function handlePlainClick(event: MouseEvent<HTMLElement>, go: () => void): boolean {
  if (event.defaultPrevented || event.button !== 0 || event.metaKey || event.ctrlKey || event.shiftKey || event.altKey) {
    return false;
  }
  event.preventDefault();
  go();
  return true;
}
