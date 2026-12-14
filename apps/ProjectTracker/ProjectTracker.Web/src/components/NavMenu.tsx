import List from '@mui/material/List';
import ListItemButton, { type ListItemButtonOwnProps } from '@mui/material/ListItemButton';
import ListItemText from '@mui/material/ListItemText';
import { createLink, useLocation } from '@tanstack/react-router';
import { forwardRef, type AnchorHTMLAttributes } from 'react';
import { implicitRoleParent } from '../features/scopeAccess/scopeAccessQuery';
import { useTabScope } from '../features/scopes/useTabScope';
import { useSession } from '../features/session/sessionQuery';

// An MUI list item that navigates with the router, so the targets are type-checked.
const ListItemAnchor = forwardRef<HTMLAnchorElement, ListItemButtonOwnProps & AnchorHTMLAttributes<HTMLAnchorElement>>(
  (props, ref) => <ListItemButton component="a" ref={ref} {...props} />,
);
const ListItemLink = createLink(ListItemAnchor);

// The pages that work in a scope (GU-112): under /s/{scope}/, in the tab's scope
const scopedAreas = [
  { to: '/s/$scope', label: 'Home' },
  { to: '/s/$scope/members', label: 'Members' },
  { to: '/s/$scope/invitations', label: 'Invitations' },
  { to: '/s/$scope/join-links', label: 'Join links' },
  { to: '/s/$scope/roles', label: 'Roles' },
  { to: '/s/$scope/policies', label: 'Policies' },
  { to: '/s/$scope/settings', label: 'Settings' },
  { to: '/s/$scope/data', label: 'Data' },
] as const;

const systemMembers = { to: '/s/$scope/system-members', label: 'System members' } as const;
// Who can open the scope (GU-116); only for scopes whose parent is below System
const access = { to: '/s/$scope/access', label: 'Access' } as const;
const settingsAdmin = { to: '/s/$scope/settings/admin', label: 'Settings admin' } as const;

const unscopedAreas = [
  { to: '/wizard', label: 'Setup' },
  { to: '/session', label: 'Session' },
  { to: '/diagnostics', label: 'Diagnostics' },
  // The sample API's Development mailbox (GU-90); only while running the Vite dev server
  ...(import.meta.env.DEV ? ([{ to: '/mailbox', label: 'Mailbox' }] as const) : []),
] as const;

export function NavMenu() {
  const { me } = useSession();
  const scope = useTabScope();
  // Settings covers a setting's page but not Settings admin, which has its own item
  const onSettingsAdmin = useLocation({ select: (l) => l.pathname.endsWith('/settings/admin') });
  // System members and Settings admin are for System Admins only; the API refuses everyone else anyway
  const withAccess = implicitRoleParent(me?.scope) ? [...scopedAreas.slice(0, 2), access, ...scopedAreas.slice(2)] : [...scopedAreas];
  const settingsAt = withAccess.findIndex((a) => a.label === 'Settings') + 1;
  const scoped = me?.isSystemAdmin
    ? [...withAccess.slice(0, 2), systemMembers, ...withAccess.slice(2, settingsAt), settingsAdmin, ...withAccess.slice(settingsAt)]
    : withAccess;
  return (
    <List component="nav" dense>
      {scoped.map((area) =>
        // Without a scope (signed out, or nowhere to be yet) the root sends the user to the Session page
        scope === null ? (
          <ListItemLink key={area.to} to="/" preload={false}>
            <ListItemText primary={area.label} />
          </ListItemLink>
        ) : (
          <ListItemLink
            key={area.to}
            to={area.to}
            params={{ scope }}
            preload="intent"
            activeOptions={{ exact: area.to === '/s/$scope' }}
            activeProps={{ selected: !(onSettingsAdmin && area.label === 'Settings') }}
          >
            <ListItemText primary={area.label} />
          </ListItemLink>
        ),
      )}
      {unscopedAreas.map((area) => (
        <ListItemLink key={area.to} to={area.to} preload="intent" activeProps={{ selected: true }}>
          <ListItemText primary={area.label} />
        </ListItemLink>
      ))}
    </List>
  );
}
