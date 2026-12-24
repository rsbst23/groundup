import IconButton from '@mui/material/IconButton';
import Menu from '@mui/material/Menu';
import Tooltip from '@mui/material/Tooltip';
import { useQuery } from '@tanstack/react-query';
import { Settings } from 'lucide-react';
import { useState } from 'react';
import type { MeDto, ResolvedScopeDto } from '../../api/types';
import { iconSize } from '../../theme/tokens';
import { scopeKey } from '../scopes/scopeTree';
import { sessionQueryOptions, useSession } from '../session/sessionQuery';
import { firstPage, isOrganizationAdmin, organizationArea } from './settingsAreas';
import { ShellMenuItem } from './ShellMenuItem';
import type { ShellItem } from './shellLinks';
import { useShellScopes } from './useShellScopes';

/** Where System administration opens: its first page (design §9). */
const SYSTEM_ADMINISTRATION = '/system/admin/organizations';

/**
 * The settings gear (GU-166, design §6), as Jira's ⚙: one entry per settings area, the pages being in the area's own
 * menu. Personal settings for everyone signed in; Organization settings in an organization for its administrators (Q9,
 * read in the organization whatever page is open); System administration for System Admins. Signed out, no gear.
 */
export function GearMenu() {
  const [anchor, setAnchor] = useState<HTMLElement | null>(null);
  const { me } = useSession();
  const { organization } = useShellScopes();
  // The organization's own permissions: a project page's session is the project's
  const orgSession = useQuery({
    ...sessionQueryOptions(organization ? scopeKey(organization.scope) : null),
    enabled: organization !== null && me !== null,
  });
  if (!me) {
    return null;
  }
  const items: ShellItem[] = [
    { label: 'Personal settings', href: '/session', enabled: true },
    ...organizationEntry(organization, orgSession.isSuccess ? orgSession.data : undefined),
    ...(me.isSystemAdmin ? [{ label: 'System administration', href: SYSTEM_ADMINISTRATION, enabled: true }] : []),
  ];
  const close = () => setAnchor(null);
  return (
    <>
      <Tooltip title="Settings">
        <IconButton color="inherit" aria-label="Settings" onClick={(event) => setAnchor(event.currentTarget)}>
          <Settings size={iconSize.toolbar} />
        </IconButton>
      </Tooltip>
      <Menu anchorEl={anchor} open={anchor !== null} onClose={close} slotProps={{ list: { 'aria-label': 'Settings', dense: true } }}>
        {items.map((item) => (
          <ShellMenuItem key={item.label} item={item} onClose={close} />
        ))}
      </Menu>
    </>
  );
}

/**
 * The gear's Organization settings entry: the area's first page, by Q9. Nothing until the organization's permissions
 * are known (`undefined`), so the entry never appears and then goes (G4).
 */
function organizationEntry(organization: ResolvedScopeDto | null, me: MeDto | null | undefined): ShellItem[] {
  if (!organization || me === undefined || !isOrganizationAdmin(organization.scope, organization.chain, me)) {
    return [];
  }
  const href = firstPage(organizationArea(organization.scope, organization.chain, me));
  return href ? [{ label: 'Organization settings', href, enabled: true }] : [];
}
