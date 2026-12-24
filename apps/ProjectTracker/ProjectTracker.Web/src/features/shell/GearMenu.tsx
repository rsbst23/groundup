import { Settings } from 'lucide-react';
import Divider from '@mui/material/Divider';
import IconButton from '@mui/material/IconButton';
import ListSubheader from '@mui/material/ListSubheader';
import Menu from '@mui/material/Menu';
import { useQuery } from '@tanstack/react-query';
import { useState } from 'react';
import { scopeKey } from '../scopes/scopeTree';
import { sessionQueryOptions, useSession } from '../session/sessionQuery';
import { ShellMenuItem } from './ShellMenuItem';
import { developerItems, organizationItems, systemItems, type ShellItem } from './shellLinks';
import { useShellScopes } from './useShellScopes';
import { iconSize } from '../../theme/tokens';

/**
 * The gear (GU-117, D6): administration. Organization (the current organization's pages, enabled by
 * the person's permissions there, whatever page is open), System (System Admins), Developer
 * (development only). Each item shown only when its section applies.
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
      items: organization ? organizationItems(organization.scope, organization.chain, orgSession.data ?? null) : [],
    },
    { title: 'System', items: systemItems(me) },
    { title: 'Developer', items: developerItems(import.meta.env.DEV) },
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
