import Box from '@mui/material/Box';
import Divider from '@mui/material/Divider';
import List from '@mui/material/List';
import ListItemButton from '@mui/material/ListItemButton';
import ListItemIcon from '@mui/material/ListItemIcon';
import ListItemText from '@mui/material/ListItemText';
import ListSubheader from '@mui/material/ListSubheader';
import Tooltip from '@mui/material/Tooltip';
import Typography from '@mui/material/Typography';
import { useQuery } from '@tanstack/react-query';
import { useRouter } from '@tanstack/react-router';
import { ArrowLeft } from 'lucide-react';
import { Fragment, useId, type MouseEvent } from 'react';
import type { ResolvedScopeDto } from '../../api/types';
import { PROJECT_LEVEL, scopeHref } from '../../routing/addresses';
import { iconSize } from '../../theme/tokens';
import { implicitRoleParent } from '../scopeAccess/scopeAccessQuery';
import { handlePlainClick } from '../scopes/scopeHref';
import { scopeKey } from '../scopes/scopeTree';
import { sessionQueryOptions, useSession } from '../session/sessionQuery';
import { organizationArea, projectArea, type SettingsArea } from './settingsAreas';
import { SidebarLink } from './Sidebar';

interface SettingsMenuProps {
  /** The area: an organization's settings, or a project's (with `project`). */
  kind: 'organization' | 'project';
  organization: ResolvedScopeDto;
  project: ResolvedScopeDto | null;
  /** Icons only, with the labels in tooltips (the sidebar's collapsed state). */
  collapsed: boolean;
  /** After a link is followed (the phone drawer closes, G3). */
  onNavigate?: () => void;
}

/** The area's menu and where Back goes; `area` is null until the permissions are known (design §4's loading rule). */
function useArea(kind: SettingsMenuProps['kind'], organization: ResolvedScopeDto, project: ResolvedScopeDto | null) {
  const { me } = useSession();
  // Organization settings reads the organization's permissions, whatever page is open (as the gear does)
  const orgSession = useQuery({
    ...sessionQueryOptions(scopeKey(organization.scope)),
    enabled: kind === 'organization' && me !== null,
  });
  if (kind === 'project' && project) {
    // A project's settings pages put the tab in the project, so the session's permissions are the project's
    const inProject = me?.scope?.scopeId === project.scope.scopeId;
    const area = inProject ? projectArea(project.scope, project.chain, me, implicitRoleParent(me?.scope) !== null) : null;
    const issues = scopeHref({ levelKey: PROJECT_LEVEL, key: project.scope.key }, [organization.scope, ...organization.chain], 'issues');
    return { title: 'Project settings', subtitle: project.scope.name, area, back: { label: `Back to ${project.scope.name}`, href: issues } };
  }
  const area = orgSession.isSuccess ? organizationArea(organization.scope, organization.chain, orgSession.data ?? null) : null;
  const forYou = scopeHref(organization.scope, organization.chain, 'for-you');
  return { title: 'Organization settings', subtitle: organization.scope.name, area, back: { label: `Back to ${organization.scope.name}`, href: forYou } };
}

/**
 * A settings area's menu (GU-166, design §4), in the sidebar's place, as Jira's settings pages: Back, the area's title
 * and the scope's name, then its pages in groups. Only the pages the person may open (Q2); a page's detail pages
 * select it. Collapsed, Back and the pages are icons with tooltips, and the groups are separated by lines.
 */
export function SettingsMenu({ kind, organization, project, collapsed, onNavigate }: SettingsMenuProps) {
  const { title, subtitle, area, back } = useArea(kind, organization, project);
  return (
    <Box component="nav" aria-label={title} sx={{ px: 1, py: 1.5 }}>
      <BackLink label={back.label} href={back.href} collapsed={collapsed} onNavigate={onNavigate} />
      {!collapsed && (
        <Box sx={{ px: 1, pt: 1.5, pb: 1 }}>
          <Typography variant="subtitle2" component="p">
            {title}
          </Typography>
          <Typography variant="caption" color="text.secondary" component="p" noWrap>
            {subtitle}
          </Typography>
        </Box>
      )}
      {area && <AreaGroups area={area} collapsed={collapsed} onNavigate={onNavigate} />}
    </Box>
  );
}

function AreaGroups({ area, collapsed, onNavigate }: { area: SettingsArea; collapsed: boolean; onNavigate?: () => void }) {
  const id = useId();
  return area.groups.map((group, index) => {
    const headingId = `${id}-${index}`;
    const showHeading = group.title !== null && !collapsed;
    return (
      <Fragment key={group.title ?? index}>
        {collapsed && index > 0 && <Divider sx={{ my: 1 }} />}
        <List
          dense
          disablePadding
          sx={{ mt: showHeading && index > 0 ? 1 : 0 }}
          aria-labelledby={showHeading ? headingId : undefined}
          aria-label={group.title !== null && !showHeading ? group.title : undefined}
          subheader={
            showHeading ? (
              <ListSubheader id={headingId} disableSticky sx={{ bgcolor: 'transparent', px: 1, lineHeight: 2.5, typography: 'overline' }}>
                {group.title}
              </ListSubheader>
            ) : undefined
          }
        >
          {group.entries.map((entry) => (
            <SidebarLink
              key={entry.href}
              href={entry.href}
              label={entry.label}
              icon={<entry.icon size={iconSize.inline} />}
              collapsed={collapsed}
              onNavigate={onNavigate}
              selectPrefix
            />
          ))}
        </List>
      </Fragment>
    );
  });
}

/** Back to the organization or the project: a link, an icon with its tooltip when collapsed. */
function BackLink({ label, href, collapsed, onNavigate }: { label: string; href: string | null; collapsed: boolean; onNavigate?: () => void }) {
  const router = useRouter();
  if (href === null) {
    return null;
  }
  const link = (
    <ListItemButton
      component="a"
      href={router.buildLocation({ to: href }).publicHref}
      aria-label={collapsed ? label : undefined}
      onClick={(event: MouseEvent<HTMLElement>) =>
        handlePlainClick(event, () => {
          onNavigate?.();
          void router.navigate({ href });
        })
      }
      sx={{ minHeight: 32, px: 1, justifyContent: collapsed ? 'center' : 'flex-start', color: 'text.secondary' }}
    >
      <ListItemIcon sx={{ minWidth: collapsed ? 0 : 32, color: 'inherit' }}>
        <ArrowLeft size={iconSize.inline} />
      </ListItemIcon>
      {!collapsed && <ListItemText primary={label} slotProps={{ primary: { noWrap: true } }} />}
    </ListItemButton>
  );
  return collapsed ? (
    <Tooltip title={label} placement="right">
      {link}
    </Tooltip>
  ) : (
    link
  );
}
