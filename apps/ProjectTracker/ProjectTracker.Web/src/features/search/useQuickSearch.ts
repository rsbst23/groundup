import { useCallback, useEffect, useState } from 'react';
import { anotherDialogOpen, isSearchShortcut, isSlashShortcut } from './searchShortcuts';

export interface QuickSearchState {
  open: boolean;
  openSearch: () => void;
  closeSearch: () => void;
}

/**
 * Quick search's open state, with its keys (GU-169, Q8): Ctrl K (Cmd K on a Mac) opens it from anywhere, also from a
 * field, and the browser's own Ctrl K does not run; `/` opens it outside fields, when no other dialog is open. Both are
 * heard on the window in the capture phase. `enabled` is false where there is no search (System pages, signed out).
 */
export function useQuickSearch(enabled: boolean): QuickSearchState {
  const [open, setOpen] = useState(false);
  const openSearch = useCallback(() => setOpen(true), []);
  const closeSearch = useCallback(() => setOpen(false), []);

  useEffect(() => {
    if (!enabled) {
      return;
    }
    const onKey = (event: KeyboardEvent) => {
      if (isSearchShortcut(event)) {
        event.preventDefault();
        setOpen(true);
      } else if (!open && isSlashShortcut(event, document.activeElement, anotherDialogOpen(document))) {
        // Not typed into the search box that takes the focus
        event.preventDefault();
        setOpen(true);
      }
    };
    window.addEventListener('keydown', onKey, true);
    return () => window.removeEventListener('keydown', onKey, true);
  }, [enabled, open]);

  // Where there is no search, nothing stays open (the person left the organization)
  return { open: enabled && open, openSearch, closeSearch };
}
