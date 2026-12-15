import ListItemText from '@mui/material/ListItemText';
import MenuItem from '@mui/material/MenuItem';
import Tooltip from '@mui/material/Tooltip';
import { useRouter } from '@tanstack/react-router';
import { handlePlainClick } from '../scopes/scopeHref';
import type { ShellItem } from './shellLinks';

interface ShellMenuItemProps {
  item: ShellItem;
  /** Closes the menu after a click. */
  onClose: () => void;
}

/**
 * A menu entry that is a real link (`href`, so Ctrl-click and middle-click open a new tab), handled by
 * the router on a plain click. A disabled entry says which permission it needs.
 */
export function ShellMenuItem({ item, onClose }: ShellMenuItemProps) {
  const router = useRouter();
  if (!item.enabled || item.href === null) {
    return (
      <Tooltip title={item.reason ?? ''} placement="left">
        {/* A disabled item takes no pointer events, so the tooltip sits on a wrapper */}
        <span>
          <MenuItem disabled dense>
            <ListItemText primary={item.label} />
          </MenuItem>
        </span>
      </Tooltip>
    );
  }
  const href = item.href;
  return (
    <MenuItem
      dense
      component="a"
      href={router.buildLocation({ to: href }).publicHref}
      onClick={(event) => {
        handlePlainClick(event, () => void router.navigate({ href }));
        onClose();
      }}
    >
      <ListItemText primary={item.label} />
    </MenuItem>
  );
}
