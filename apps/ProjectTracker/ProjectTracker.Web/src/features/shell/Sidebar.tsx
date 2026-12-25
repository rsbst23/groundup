import Box from '@mui/material/Box';
import List from '@mui/material/List';
import ListItemButton from '@mui/material/ListItemButton';
import ListItemIcon from '@mui/material/ListItemIcon';
import ListItemText from '@mui/material/ListItemText';
import Tooltip from '@mui/material/Tooltip';
import { useRouter, useRouterState } from '@tanstack/react-router';
import { Clock, Inbox, Star } from 'lucide-react';
import type { MouseEvent, ReactNode } from 'react';
import type { ResolvedScopeDto } from '../../api/types';
import { canonicalPathname, scopeHref } from '../../routing/addresses';
import { iconSize } from '../../theme/tokens';
import { handlePlainClick } from '../scopes/scopeHref';
import { selects } from './settingsAreas';
import { SidebarProjects } from './SidebarProjects';

interface SidebarProps {
  organization: ResolvedScopeDto;
  /** Icons only, with the labels in tooltips (GU-165, D8). */
  collapsed: boolean;
  /** After a link is followed (the phone drawer closes). */
  onNavigate?: () => void;
}

/**
 * The sidebar (GU-117, D6; GU-165, design §8), as Jira's: your work (For you, Recent, Starred) and Projects. No
 * administration: that is the gear's and a project's •••.
 */
export function Sidebar({ organization, collapsed, onNavigate }: SidebarProps) {
  const at = (page: string) => scopeHref(organization.scope, organization.chain, page);
  return (
    <List component="nav" aria-label="Work" dense sx={{ px: 1, py: 1.5 }}>
      <SidebarLink href={at('for-you')} label="For you" icon={<Inbox size={iconSize.inline} />} collapsed={collapsed} onNavigate={onNavigate} />
      <SidebarLink href={at('recent')} label="Recent" icon={<Clock size={iconSize.inline} />} collapsed={collapsed} onNavigate={onNavigate} />
      <SidebarLink href={at('starred')} label="Starred" icon={<Star size={iconSize.inline} />} collapsed={collapsed} onNavigate={onNavigate} />
      <SidebarProjects organization={organization} collapsed={collapsed} onNavigate={onNavigate} />
    </List>
  );
}

interface SidebarLinkProps {
  href: string | null;
  label: string;
  icon: ReactNode;
  collapsed: boolean;
  onNavigate?: () => void;
  /** Selected on all of the project's pages, not only this one. */
  wholeProject?: boolean;
  /** The project's key: its issues' own pages select it too. */
  projectKey?: string;
  /** Shown at the end of the row on hover and focus (a project's •••), never when collapsed. */
  actions?: ReactNode;
  /** Selected on the pages under it too (a settings page's detail pages, GU-166). */
  selectPrefix?: boolean;
  /** Shown after the label, never when collapsed (a starred project's star, GU-122). */
  after?: ReactNode;
}

/** A sidebar link: an icon and a label; collapsed, the icon with the label as its tooltip and name. */
export function SidebarLink({ href, label, icon, collapsed, onNavigate, wholeProject = false, projectKey, actions, selectPrefix = false, after }: SidebarLinkProps) {
  const router = useRouter();
  const pathname = useRouterState({ select: (s) => canonicalPathname(s.location.pathname) });
  if (href === null) {
    return null;
  }
  const location = router.buildLocation({ to: href });
  // GU-92: an issue's own page (/{slug}/browse/WEB-12) is one of its project's pages
  const [, organization, page, issueKey] = pathname.split('/');
  const onItsIssue =
    projectKey !== undefined && page === 'browse' && organization === location.pathname.split('/')[1] && Boolean(issueKey?.toUpperCase().startsWith(`${projectKey}-`));
  const selected = selects(pathname, location.pathname, selectPrefix) || onItsIssue || (wholeProject && pathname.startsWith(`${location.pathname.replace(/\/issues$/, '')}/`));
  const link = (
    <ListItemButton
      component="a"
      href={location.publicHref}
      selected={selected}
      aria-current={selected ? 'page' : undefined}
      aria-label={collapsed ? label : undefined}
      onClick={(event: MouseEvent<HTMLElement>) =>
        handlePlainClick(event, () => {
          onNavigate?.();
          void router.navigate({ href });
        })
      }
      sx={{ minHeight: 32, px: 1, justifyContent: collapsed ? 'center' : 'flex-start' }}
    >
      <ListItemIcon sx={{ minWidth: collapsed ? 0 : 32, color: selected ? 'primary.main' : 'text.secondary' }}>{icon}</ListItemIcon>
      {!collapsed && <ListItemText primary={label} slotProps={{ primary: { noWrap: true } }} />}
      {!collapsed && after}
    </ListItemButton>
  );
  if (collapsed) {
    return (
      <Tooltip title={label} placement="right">
        {link}
      </Tooltip>
    );
  }
  if (!actions) {
    return link;
  }
  return (
    <Box
      sx={{
        position: 'relative',
        // The row's actions show on hover and when anything in the row has the keyboard focus
        '& .sidebar-actions': { opacity: 0 },
        '&:hover .sidebar-actions, &:focus-within .sidebar-actions': { opacity: 1 },
      }}
    >
      {link}
      <Box className="sidebar-actions" sx={{ position: 'absolute', right: 4, top: '50%', transform: 'translateY(-50%)' }}>
        {actions}
      </Box>
    </Box>
  );
}
