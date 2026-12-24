import Button from '@mui/material/Button';
import Divider from '@mui/material/Divider';
import ListItemIcon from '@mui/material/ListItemIcon';
import ListItemText from '@mui/material/ListItemText';
import Menu from '@mui/material/Menu';
import MenuItem from '@mui/material/MenuItem';
import Typography from '@mui/material/Typography';
import { useRouter } from '@tanstack/react-router';
import { ChevronDown, Plus } from 'lucide-react';
import { useState, type MouseEvent } from 'react';
import { getHostSlug, scopeHref } from '../../routing/addresses';
import { iconSize } from '../../theme/tokens';
import { handlePlainClick } from '../scopes/scopeHref';
import { useSession } from '../session/sessionQuery';
import { scopeInitial } from './identity';
import { ScopeAvatar } from './ScopeAvatar';
import { organizationLink } from './shellLinks';
import { useShellScopes } from './useShellScopes';

/** Where System's pages start, for a System Admin (as the gear's System section). */
const SYSTEM_HOME = '/system/admin/members';

/**
 * The organization switcher (GU-165, design §4), top-left where Jira puts site and app switching: the current
 * organization (System in System), and a menu of the person's organizations (an enterprise one on its own address, a
 * page load), System for a System Admin, and Create an organization (the Session page until GU-167).
 */
export function OrganizationSwitcher() {
  const router = useRouter();
  const [anchor, setAnchor] = useState<HTMLElement | null>(null);
  const { me, tenants } = useSession();
  const { organization, inSystem } = useShellScopes();
  if (!me) {
    return null;
  }

  const close = () => setAnchor(null);
  const go = (event: MouseEvent<HTMLElement>, href: string, otherHost: boolean) => {
    // Another host is a page load; this host's are the router's
    if (!otherHost) {
      handlePlainClick(event, () => void router.navigate({ href }));
    }
    close();
  };
  const currentName = inSystem ? 'System' : (organization?.scope.name ?? null);

  return (
    <>
      <Button
        color="inherit"
        aria-label={`Organization: ${currentName ?? 'none'}`}
        aria-haspopup="menu"
        aria-expanded={anchor !== null}
        onClick={(event) => setAnchor(event.currentTarget)}
        endIcon={<ChevronDown size={iconSize.inline} />}
        sx={{ px: 1, gap: 1, maxWidth: 280 }}
      >
        {/* In the label, not startIcon: MUI sizes whatever sits in startIcon, which would enlarge the letter */}
        {inSystem ? (
          <ScopeAvatar id="system" letters="S" />
        ) : (
          organization && <ScopeAvatar id={organization.scope.scopeId} letters={scopeInitial(organization.scope.name)} />
        )}
        <Typography variant="subtitle2" component="span" noWrap>
          {currentName ?? 'No organization'}
        </Typography>
      </Button>
      <Menu
        anchorEl={anchor}
        open={anchor !== null}
        onClose={close}
        slotProps={{ list: { 'aria-label': 'Organizations', dense: true }, paper: { sx: { minWidth: 260 } } }}
      >
        {tenants.map((tenant) => {
          const current = !inSystem && tenant.id === organization?.scope.scopeId;
          // The current organization is here, on this address (its own host or the shared one): never another host
          const here = current && organization ? (scopeHref(organization.scope, organization.chain, 'for-you') ?? '/') : null;
          const link = here ? { href: here, otherHost: false } : organizationLink(tenant, window.location, getHostSlug());
          return (
            <MenuItem
              key={tenant.id}
              dense
              role="menuitemradio"
              aria-checked={current}
              selected={current}
              component="a"
              href={link.href}
              onClick={(event: MouseEvent<HTMLElement>) => go(event, link.href, link.otherHost)}
            >
              <ListItemIcon>
                <ScopeAvatar id={tenant.id} letters={scopeInitial(tenant.name)} size={20} />
              </ListItemIcon>
              <ListItemText primary={tenant.name} secondary={link.otherHost ? 'Its own address' : undefined} />
            </MenuItem>
          );
        })}
        {me.isSystemAdmin && (
          <MenuItem
            dense
            role="menuitemradio"
            aria-checked={inSystem}
            selected={inSystem}
            component="a"
            href={SYSTEM_HOME}
            onClick={(event: MouseEvent<HTMLElement>) => go(event, SYSTEM_HOME, false)}
          >
            <ListItemIcon>
              <ScopeAvatar id="system" letters="S" size={20} />
            </ListItemIcon>
            <ListItemText primary="System" />
          </MenuItem>
        )}
        {(tenants.length > 0 || me.isSystemAdmin) && <Divider />}
        <MenuItem
          dense
          component="a"
          href="/session"
          onClick={(event: MouseEvent<HTMLElement>) => go(event, '/session', false)}
        >
          <ListItemIcon>
            <Plus size={iconSize.inline} />
          </ListItemIcon>
          <ListItemText primary="Create an organization" />
        </MenuItem>
      </Menu>
    </>
  );
}
