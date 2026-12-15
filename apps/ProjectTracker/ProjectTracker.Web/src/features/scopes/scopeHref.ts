import type { MouseEvent } from 'react';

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
