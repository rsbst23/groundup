import { Check, CircleUserRound } from 'lucide-react';
import Button from '@mui/material/Button';
import Divider from '@mui/material/Divider';
import IconButton from '@mui/material/IconButton';
import ListItemIcon from '@mui/material/ListItemIcon';
import ListItemText from '@mui/material/ListItemText';
import ListSubheader from '@mui/material/ListSubheader';
import Menu from '@mui/material/Menu';
import MenuItem from '@mui/material/MenuItem';
import { useColorScheme } from '@mui/material/styles';
import { useRouter } from '@tanstack/react-router';
import { useState } from 'react';
import { getHostSlug } from '../../routing/addresses';
import { colorSchemeConfig, themeModes, type ThemeMode } from '../../theme/colorSchemeConfig';
import { handlePlainClick } from '../scopes/scopeHref';
import { useSession } from '../session/sessionQuery';
import { useSessionActions } from '../session/useSessionActions';
import { useStartSignIn } from '../session/useStartSignIn';
import { organizationLink } from './shellLinks';
import { useShellScopes } from './useShellScopes';
import { iconSize } from '../../theme/tokens';

/**
 * The profile menu (GU-117, D6): who is signed in, Switch organization (a community organization on
 * this host, an enterprise one on its own), Theme (GU-164), Session, Sign out. Signed out, a Sign in button.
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
        <CircleUserRound size={iconSize.toolbar} />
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
                // Another host is a page load; this host's are the router's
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
        <ThemeChoice onChosen={close} />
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

/**
 * Theme: Light, Dark or System (GU-164), kept in this browser. Moves to the account menu in GU-165. Until MUI has
 * read the stored choice (`mode` undefined on the first render), System shows as chosen, as it is the default.
 */
function ThemeChoice({ onChosen }: { onChosen: () => void }) {
  const { mode, setMode } = useColorScheme();
  const current: ThemeMode = mode ?? colorSchemeConfig.defaultMode;
  return (
    <>
      <ListSubheader>Theme</ListSubheader>
      {themeModes.map((choice) => (
        <MenuItem
          key={choice.mode}
          dense
          role="menuitemradio"
          aria-checked={current === choice.mode}
          onClick={() => {
            setMode(choice.mode);
            onChosen();
          }}
        >
          <ListItemIcon>{current === choice.mode && <Check size={iconSize.inline} />}</ListItemIcon>
          <ListItemText primary={choice.label} />
        </MenuItem>
      ))}
    </>
  );
}
