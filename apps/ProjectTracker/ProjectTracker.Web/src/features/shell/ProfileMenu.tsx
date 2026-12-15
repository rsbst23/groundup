import AccountCircle from '@mui/icons-material/AccountCircle';
import Button from '@mui/material/Button';
import Divider from '@mui/material/Divider';
import IconButton from '@mui/material/IconButton';
import ListItemText from '@mui/material/ListItemText';
import ListSubheader from '@mui/material/ListSubheader';
import Menu from '@mui/material/Menu';
import MenuItem from '@mui/material/MenuItem';
import { useRouter } from '@tanstack/react-router';
import { useState } from 'react';
import { getHostSlug } from '../../routing/addresses';
import { handlePlainClick } from '../scopes/scopeHref';
import { useSession } from '../session/sessionQuery';
import { useSessionActions } from '../session/useSessionActions';
import { useStartSignIn } from '../session/useStartSignIn';
import { organizationLink } from './shellLinks';
import { useShellScopes } from './useShellScopes';

/**
 * The profile menu (GU-117, D6): who is signed in, Switch organization (a community organization on
 * this host, an enterprise one on its own), Session, Sign out. Signed out, a Sign in button.
 */
export function ProfileMenu() {
  const router = useRouter();
  const [anchor, setAnchor] = useState<HTMLElement | null>(null);
  const { me, isLoading, tenants } = useSession();
  const { organization } = useShellScopes();
  const startSignIn = useStartSignIn();
  const { signOutEverywhere } = useSessionActions();

  if (isLoading) {
    return null;
  }
  if (!me) {
    return (
      <Button color="inherit" size="small" loading={startSignIn.isPending} onClick={() => startSignIn.mutate({ kind: 'login' })}>
        Sign in
      </Button>
    );
  }

  const close = () => setAnchor(null);
  const others = tenants.filter((t) => t.id !== organization?.scope.scopeId);
  return (
    <>
      <IconButton color="inherit" aria-label="Profile" onClick={(event) => setAnchor(event.currentTarget)}>
        <AccountCircle />
      </IconButton>
      <Menu anchorEl={anchor} open={anchor !== null} onClose={close} slotProps={{ list: { 'aria-label': 'Profile', dense: true } }}>
        <MenuItem disabled dense sx={{ '&.Mui-disabled': { opacity: 1 } }}>
          <ListItemText primary={me.displayName ?? me.email} secondary={me.displayName ? me.email : undefined} />
        </MenuItem>
        {others.length > 0 && <Divider />}
        {others.length > 0 && <ListSubheader>Switch organization</ListSubheader>}
        {others.map((tenant) => {
          const link = organizationLink(tenant, window.location, getHostSlug());
          return (
            <MenuItem
              key={tenant.id}
              dense
              component="a"
              href={link.href}
              onClick={(event) => {
                // Another host is a page load (its own sign-in cookie); this host's are the router's
                if (!link.otherHost) {
                  handlePlainClick(event, () => void router.navigate({ href: link.href }));
                }
                close();
              }}
            >
              <ListItemText primary={tenant.name} secondary={link.otherHost ? 'Its own address' : undefined} />
            </MenuItem>
          );
        })}
        <Divider />
        <MenuItem
          dense
          component="a"
          href="/session"
          onClick={(event) => {
            handlePlainClick(event, () => void router.navigate({ to: '/session' }));
            close();
          }}
        >
          <ListItemText primary="Session" />
        </MenuItem>
        <MenuItem
          dense
          disabled={signOutEverywhere.isPending}
          onClick={() => {
            close();
            signOutEverywhere.mutate();
          }}
        >
          <ListItemText primary="Sign out" secondary="This app and the Keycloak session" />
        </MenuItem>
      </Menu>
    </>
  );
}
