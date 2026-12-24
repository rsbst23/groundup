import useMediaQuery from '@mui/material/useMediaQuery';
import { useCallback, useEffect, useState } from 'react';

/**
 * The sidebar's widths and modes (GU-165, design §2): wide (1100px and more) and narrow (600 to 1099px) have a
 * permanent sidebar, expanded or collapsed to icons; a phone (below 600px) has a drawer over the page.
 */
export const SIDEBAR_WIDTH = { expanded: 240, collapsed: 56 } as const;
export type SidebarMode = 'wide' | 'narrow' | 'phone';

/** Where the person's choice is kept: `expanded` or `collapsed`. */
export const SIDEBAR_STORAGE_KEY = 'pt-sidebar';

/** A stored choice, or null for none (a bad value counts as none). */
export function readStoredChoice(value: string | null): 'expanded' | 'collapsed' | null {
  return value === 'expanded' || value === 'collapsed' ? value : null;
}

/** Collapsed or not: the person's choice, else wide starts expanded and narrow collapsed. */
export function isCollapsed(stored: 'expanded' | 'collapsed' | null, mode: SidebarMode): boolean {
  return stored === null ? mode === 'narrow' : stored === 'collapsed';
}

/** Whether the focus is where the key belongs to the field (an input, a text area, a select, editable content). */
export function isTypingTarget(element: Element | null): boolean {
  if (!element) {
    return false;
  }
  const tag = element.tagName;
  return tag === 'INPUT' || tag === 'TEXTAREA' || tag === 'SELECT' || (element as HTMLElement).isContentEditable;
}

/** Ctrl [ (Cmd [ on a Mac), as Jira's. */
export function isToggleShortcut(event: Pick<KeyboardEvent, 'key' | 'ctrlKey' | 'metaKey' | 'altKey' | 'shiftKey'>): boolean {
  return event.key === '[' && (event.ctrlKey || event.metaKey) && !event.altKey && !event.shiftKey;
}

function stored(): 'expanded' | 'collapsed' | null {
  try {
    return readStoredChoice(window.localStorage.getItem(SIDEBAR_STORAGE_KEY));
  } catch {
    return null;
  }
}

export interface SidebarState {
  mode: SidebarMode;
  /** The permanent sidebar's state (wide and narrow). */
  collapsed: boolean;
  /** The phone drawer's state. */
  drawerOpen: boolean;
  /** The top bar's toggle and Ctrl [: collapse or expand, or on a phone open or close the drawer. */
  toggle: () => void;
  closeDrawer: () => void;
}

/** The sidebar's state, with Ctrl [ (outside fields) to toggle it. `enabled` is false where there is no sidebar. */
export function useSidebarState(enabled: boolean): SidebarState {
  const phone = useMediaQuery('(max-width:599.95px)', { noSsr: true });
  const narrow = useMediaQuery('(max-width:1099.95px)', { noSsr: true });
  const mode: SidebarMode = phone ? 'phone' : narrow ? 'narrow' : 'wide';
  const [choice, setChoice] = useState(stored);
  const [drawerOpen, setDrawerOpen] = useState(false);
  const collapsed = isCollapsed(choice, mode);

  const toggle = useCallback(() => {
    if (mode === 'phone') {
      setDrawerOpen((open) => !open);
      return;
    }
    const next = collapsed ? 'expanded' : 'collapsed';
    setChoice(next);
    try {
      window.localStorage.setItem(SIDEBAR_STORAGE_KEY, next);
    } catch {
      // A browser that keeps nothing keeps the choice for this page only
    }
  }, [mode, collapsed]);
  const closeDrawer = useCallback(() => setDrawerOpen(false), []);

  useEffect(() => {
    if (!enabled) {
      return;
    }
    const onKey = (event: KeyboardEvent) => {
      if (isToggleShortcut(event) && !isTypingTarget(document.activeElement)) {
        event.preventDefault();
        toggle();
      }
    };
    window.addEventListener('keydown', onKey);
    return () => window.removeEventListener('keydown', onKey);
  }, [enabled, toggle]);

  // The drawer exists at the phone width only: wider, it counts as closed (and opens closed when the width comes back)
  return { mode, collapsed, drawerOpen: mode === 'phone' && drawerOpen, toggle, closeDrawer };
}
