import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import Divider from '@mui/material/Divider';
import IconButton from '@mui/material/IconButton';
import ListItemText from '@mui/material/ListItemText';
import Menu from '@mui/material/Menu';
import MenuItem from '@mui/material/MenuItem';
import Typography from '@mui/material/Typography';
import { useRouter } from '@tanstack/react-router';
import { useState } from 'react';
import { handlePlainClick } from '../scopes/scopeHref';
import { useSession } from '../session/sessionQuery';
import { useSessionActions } from '../session/useSessionActions';
import { useStartSignIn } from '../session/useStartSignIn';
import { personInitials } from './identity';
import { ScopeAvatar } from './ScopeAvatar';
import { ThemeChoice } from './ThemeChoice';

/**
 * The account menu (GU-165, design §5), as Jira's: who is signed in, Profile and sessions, Theme, Sign out. Switching
 * organization is the top-left switcher's (D2). Signed out, a Sign in button.
 */
export function AccountMenu() {
  const router = useRouter();
  const [anchor, setAnchor] = useState<HTMLElement | null>(null);
  const { me, isLoading } = useSession();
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
  return (
    <>
      <IconButton aria-label="Account" onClick={(event) => setAnchor(event.currentTarget)} sx={{ p: 0.5 }}>
        <ScopeAvatar id={me.userId} letters={personInitials(me.displayName, me.email)} shape="circle" size={28} />
      </IconButton>
      <Menu
        anchorEl={anchor}
        open={anchor !== null}
        onClose={close}
        anchorOrigin={{ vertical: 'bottom', horizontal: 'right' }}
        transformOrigin={{ vertical: 'top', horizontal: 'right' }}
        slotProps={{ list: { 'aria-label': 'Account', dense: true }, paper: { sx: { minWidth: 260 } } }}
      >
        <Box sx={{ px: 2, py: 1, display: 'flex', gap: 1.5, alignItems: 'center' }}>
          <ScopeAvatar id={me.userId} letters={personInitials(me.displayName, me.email)} shape="circle" size={32} />
          <Box sx={{ minWidth: 0 }}>
            <Typography variant="subtitle1" noWrap>
              {me.displayName ?? me.email}
            </Typography>
            {me.displayName && (
              <Typography variant="body2" color="text.secondary" noWrap>
                {me.email}
              </Typography>
            )}
          </Box>
        </Box>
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
          <ListItemText primary="Profile and sessions" />
        </MenuItem>
        <Divider />
        <ThemeChoice onChosen={close} />
        <Divider />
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
