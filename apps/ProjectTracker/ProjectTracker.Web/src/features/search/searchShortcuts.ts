import { isTypingTarget } from '../shell/useSidebarState';

/** Ctrl K (Cmd K on a Mac), as Jira's command palette: opens quick search from anywhere, also from a field (Q8). */
export function isSearchShortcut(event: Pick<KeyboardEvent, 'key' | 'ctrlKey' | 'metaKey' | 'altKey' | 'shiftKey'>): boolean {
  return event.key.toLowerCase() === 'k' && (event.ctrlKey || event.metaKey) && !event.altKey && !event.shiftKey;
}

/** The part of a document `anotherDialogOpen` reads (so a test needs no browser). */
export interface DialogRoot {
  querySelectorAll: (selector: string) => ArrayLike<Pick<Element, 'contains'>>;
}

/**
 * Whether a dialog, menu or popover other than quick search's own panel is open. MUI puts every modal and popover under
 * an element with `role="presentation"`, and a dialog itself has `role="dialog"`. `ownPanel` is quick search's own
 * element (and what holds it) and does not count.
 */
export function anotherDialogOpen(root: DialogRoot, ownPanel: Pick<Element, 'contains'> | null = null): boolean {
  const open = Array.from(root.querySelectorAll('[role="dialog"], [role="alertdialog"], [role="menu"], [role="presentation"]'));
  // An element is the panel's, or holds the panel (MUI's modal root around the dialog), or is inside it
  return open.some((element) => !ownPanel || (element !== ownPanel && !ownPanel.contains(element as Node) && !element.contains(ownPanel as Node)));
}

/**
 * `/` opens quick search (Q8): only when the focus is not in a field, no Ctrl, Alt or Cmd is held, no text is being
 * composed (an IME), and no other dialog is open. A `/` typed in a field is typed.
 */
export function isSlashShortcut(
  event: Pick<KeyboardEvent, 'key' | 'ctrlKey' | 'metaKey' | 'altKey' | 'isComposing' | 'keyCode'>,
  activeElement: Element | null,
  otherDialogOpen: boolean,
): boolean {
  return (
    event.key === '/' &&
    !event.ctrlKey &&
    !event.metaKey &&
    !event.altKey &&
    !event.isComposing &&
    event.keyCode !== 229 &&
    !isTypingTarget(activeElement) &&
    !otherDialogOpen
  );
}
