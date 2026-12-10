import List from '@mui/material/List';
import ListItemButton, { type ListItemButtonOwnProps } from '@mui/material/ListItemButton';
import ListItemText from '@mui/material/ListItemText';
import { createLink } from '@tanstack/react-router';
import { forwardRef, type AnchorHTMLAttributes } from 'react';
import { useSession } from '../features/session/sessionQuery';

/** The built-in System Admin role's name (AuthRoleNames.SystemAdmin), as the session lists it. */
const SYSTEM_ADMIN_ROLE = 'System Admin';

// An MUI list item that navigates with the router, so the targets are type-checked.
const ListItemAnchor = forwardRef<HTMLAnchorElement, ListItemButtonOwnProps & AnchorHTMLAttributes<HTMLAnchorElement>>(
  (props, ref) => <ListItemButton component="a" ref={ref} {...props} />,
);
const ListItemLink = createLink(ListItemAnchor);

const areas = [
  { to: '/', label: 'Home' },
  { to: '/wizard', label: 'Setup' },
  { to: '/session', label: 'Session' },
  { to: '/members', label: 'Members' },
  { to: '/invitations', label: 'Invitations' },
  { to: '/join-links', label: 'Join links' },
  { to: '/roles', label: 'Roles' },
  { to: '/policies', label: 'Policies' },
  { to: '/settings', label: 'Settings' },
  { to: '/data', label: 'Data' },
  { to: '/diagnostics', label: 'Diagnostics' },
  // The sample API's Development mailbox (GU-90); only while running the Vite dev server
  ...(import.meta.env.DEV ? ([{ to: '/mailbox', label: 'Mailbox' }] as const) : []),
] as const;

export function NavMenu() {
  const { me } = useSession();
  // System members is for System Admins only; the API refuses everyone else anyway
  const shown = me?.roles.includes(SYSTEM_ADMIN_ROLE)
    ? [...areas.slice(0, 4), { to: '/system-members', label: 'System members' } as const, ...areas.slice(4)]
    : areas;
  return (
    <List component="nav" dense>
      {shown.map((area) => (
        <ListItemLink
          key={area.to}
          to={area.to}
          preload="intent"
          activeOptions={{ exact: area.to === '/' }}
          activeProps={{ selected: true }}
        >
          <ListItemText primary={area.label} />
        </ListItemLink>
      ))}
    </List>
  );
}
