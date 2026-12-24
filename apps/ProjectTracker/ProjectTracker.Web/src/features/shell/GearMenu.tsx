import { Settings } from 'lucide-react';
import Divider from '@mui/material/Divider';
import IconButton from '@mui/material/IconButton';
import ListSubheader from '@mui/material/ListSubheader';
import Menu from '@mui/material/Menu';
import { useQuery } from '@tanstack/react-query';
import { useState } from 'react';
import type { MeDto, ResolvedScopeDto } from '../../api/types';
import { scopeKey } from '../scopes/scopeTree';
import { sessionQueryOptions, useSession } from '../session/sessionQuery';
import { ShellMenuItem } from './ShellMenuItem';
import { firstPage, isOrganizationAdmin, organizationArea } from './settingsAreas';
import { systemItems, type ShellItem } from './shellLinks';
import { useShellScopes } from './useShellScopes';
import { iconSize } from '../../theme/tokens';

/**
 * The gear (GU-117, D6): administration. Organization (Organization settings, GU-166: for those who may open one of
 * its pages that needs a permission, Q9, read in the organization whatever page is open) and System (System Admins); the development pages are in the
 * developer panel (GU-165). Each item shown only when its section applies.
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

  const sections: { title: string; items: ShellItem[] }[] = [
    {
      title: organization ? `Organization: ${organization.scope.name}` : 'Organization',
      items: organizationEntry(organization, orgSession.isSuccess ? orgSession.data : undefined),
    },
    { title: 'System', items: systemItems(me) },
  ].filter((s) => s.items.length > 0);

  if (sections.length === 0) {
    return null;
  }
  const close = () => setAnchor(null);
  return (
    <>
      <IconButton color="inherit" aria-label="Administration" onClick={(event) => setAnchor(event.currentTarget)}>
        <Settings size={iconSize.toolbar} />
      </IconButton>
      <Menu anchorEl={anchor} open={anchor !== null} onClose={close} slotProps={{ list: { 'aria-label': 'Administration', dense: true } }}>
        {sections.flatMap((section, index) => [
          index > 0 ? <Divider key={`${section.title}-divider`} /> : null,
          <ListSubheader key={section.title}>{section.title}</ListSubheader>,
          ...section.items.map((item) => <ShellMenuItem key={`${section.title}-${item.label}`} item={item} onClose={close} />),
        ])}
      </Menu>
    </>
  );
}

/**
 * The gear's Organization settings entry (GU-166, design §6): the area's first page, by Q9. Nothing until the
 * organization's permissions are known (undefined), so the entry never appears and then goes (G4).
 */
function organizationEntry(organization: ResolvedScopeDto | null, me: MeDto | null | undefined): ShellItem[] {
  if (!organization || me === undefined || !isOrganizationAdmin(organization.scope, organization.chain, me)) {
    return [];
  }
  const href = firstPage(organizationArea(organization.scope, organization.chain, me));
  return href ? [{ label: 'Organization settings', href, enabled: true }] : [];
}
