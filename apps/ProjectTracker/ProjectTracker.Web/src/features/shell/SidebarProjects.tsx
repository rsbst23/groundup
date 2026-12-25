import Alert from '@mui/material/Alert';
import Box from '@mui/material/Box';
import IconButton from '@mui/material/IconButton';
import ListItemText from '@mui/material/ListItemText';
import Menu from '@mui/material/Menu';
import MenuItem from '@mui/material/MenuItem';
import Snackbar from '@mui/material/Snackbar';
import Tooltip from '@mui/material/Tooltip';
import Typography from '@mui/material/Typography';
import { useQuery } from '@tanstack/react-query';
import { useRouter } from '@tanstack/react-router';
import { Ellipsis, LayoutGrid, Plus, Star } from 'lucide-react';
import { useEffect, useState, type MouseEvent } from 'react';
import { ApiError } from '../../api/errors';
import type { ResolvedScopeDto } from '../../api/types';
import { PROJECT_LEVEL, scopeHref } from '../../routing/addresses';
import { iconSize } from '../../theme/tokens';
import { ProjectPermissionKeys } from '../access/permissions';
import { handlePlainClick } from '../scopes/scopeHref';
import { useSession } from '../session/sessionQuery';
import { sidebarProjects } from '../stars/sidebarProjects';
import { starErrorText, starredProjectsQueryOptions, useIsStarred, useToggleStar } from '../stars/starsQuery';
import { CreateProjectDialog } from './CreateProjectDialog';
import { scopeInitial } from './identity';
import { projectQueryOptions, projectsPageQueryOptions } from './projectsQuery';
import { forgetRecentProject, MAX_RECENT_PROJECTS, useRecentProjects } from './recentProjects';
import { ScopeAvatar } from './ScopeAvatar';
import { SidebarLink } from './Sidebar';
import { useCanCreateProject } from './useCanCreateProject';
import { useCanInProject } from './useProjectCan';

interface SidebarProjectsProps {
  organization: ResolvedScopeDto;
  collapsed: boolean;
  onNavigate?: () => void;
}

/**
 * The sidebar's Projects (GU-113, GU-165 design §8, D5), as Jira's: a heading with + (create a project, for those who
 * may) and ••• (View all projects); the projects the person opened last (the first five they can open until they have
 * opened any), each with a ••• that has Project settings for those who may change the project (D11); then View all
 * projects with the count. GU-122: the starred projects come first, then the recent ones not starred, 5 in all; every
 * row's ••• has Star project.
 */
export function SidebarProjects({ organization, collapsed, onNavigate }: SidebarProjectsProps) {
  const router = useRouter();
  const { me } = useSession();
  const canCreate = useCanCreateProject(organization);
  const [creating, setCreating] = useState(false);
  const [menu, setMenu] = useState<HTMLElement | null>(null);
  const recent = useRecentProjects(me?.userId, organization.scope.scopeId);
  // GU-122: starred first, then recent ones not starred, 5 in all (while the stars load, the recent ones show alone)
  const stars = useQuery(starredProjectsQueryOptions(organization.scope.scopeId));
  const rows = sidebarProjects(
    (stars.data ?? []).map((s) => ({ id: s.projectId, key: s.key, name: s.name })),
    recent,
  );
  const firstPage = useQuery(projectsPageQueryOptions(organization.scope.scopeId, 1, MAX_RECENT_PROJECTS, ''));
  const chain = [organization.scope, ...organization.chain];
  const allProjects = scopeHref(organization.scope, organization.chain, 'projects');
  const total = firstPage.data?.totalRecords ?? 0;

  const create = canCreate ? (
    <Tooltip title="Create project" placement={collapsed ? 'right' : 'top'}>
      <IconButton size="small" aria-label="Create project" onClick={() => setCreating(true)}>
        <Plus size={iconSize.inline} />
      </IconButton>
    </Tooltip>
  ) : null;

  return (
    <>
      {collapsed ? (
        <Box sx={{ display: 'flex', justifyContent: 'center', pt: 1.5 }}>{create}</Box>
      ) : (
        <Box sx={{ display: 'flex', alignItems: 'center', pl: 1, pr: 0.5, pt: 2, pb: 0.5 }}>
          <Typography variant="overline" color="text.secondary" sx={{ flexGrow: 1 }}>
            Projects
          </Typography>
          {create}
          <IconButton size="small" aria-label="More project options" onClick={(event) => setMenu(event.currentTarget)}>
            <Ellipsis size={iconSize.inline} />
          </IconButton>
          <Menu anchorEl={menu} open={menu !== null} onClose={() => setMenu(null)} slotProps={{ list: { 'aria-label': 'Projects', dense: true } }}>
            <MenuItem
              dense
              component="a"
              href={allProjects ?? undefined}
              onClick={(event: MouseEvent<HTMLElement>) => {
                setMenu(null);
                if (allProjects) {
                  handlePlainClick(event, () => {
                    onNavigate?.();
                    void router.navigate({ href: allProjects });
                  });
                }
              }}
            >
              <ListItemText primary="View all projects" />
            </MenuItem>
          </Menu>
        </Box>
      )}
      {rows.length > 0
        ? rows.map(({ project, starred }) =>
            starred ? (
              // A starred project comes from the stars list, which holds only projects the person may open, as they are now
              <ProjectRow
                key={project.id}
                organization={organization}
                id={project.id}
                name={project.name}
                href={scopeHref({ levelKey: PROJECT_LEVEL, key: project.key }, chain, 'issues')}
                projectKey={project.key}
                collapsed={collapsed}
                onNavigate={onNavigate}
                starred
              />
            ) : (
              <RecentProject key={project.id} organization={organization} id={project.id} name={project.name} projectKey={project.key} collapsed={collapsed} onNavigate={onNavigate} />
            ),
          )
        : (firstPage.data?.items ?? []).map((project) => (
            <ProjectRow
              key={project.id}
              organization={organization}
              id={project.id}
              name={project.name}
              href={scopeHref({ levelKey: PROJECT_LEVEL, key: project.key }, chain, 'issues')}
              projectKey={project.key ?? undefined}
              collapsed={collapsed}
              onNavigate={onNavigate}
            />
          ))}
      {!collapsed && rows.length === 0 && firstPage.isSuccess && (firstPage.data?.items.length ?? 0) === 0 && (
        <Typography variant="body2" color="text.secondary" sx={{ px: 1, py: 0.5 }}>
          No projects yet.
        </Typography>
      )}
      <SidebarLink
        href={allProjects}
        label={total > 0 ? `View all projects (${total.toLocaleString()})` : 'View all projects'}
        icon={<LayoutGrid size={iconSize.inline} />}
        collapsed={collapsed}
        onNavigate={onNavigate}
      />
      {creating && <CreateProjectDialog organization={organization} onClose={() => setCreating(false)} />}
    </>
  );
}

/**
 * A recent project (GU-113): asked for by its id, so a key changed or reused since is no problem; one the person can no
 * longer open, or that was deleted (404), is left out and forgotten.
 */
function RecentProject({ organization, id, name, projectKey, collapsed, onNavigate }: { organization: ResolvedScopeDto; id: string; name: string; projectKey: string; collapsed: boolean; onNavigate?: () => void }) {
  const { me } = useSession();
  const project = useQuery(projectQueryOptions(id));
  const gone = project.error instanceof ApiError && project.error.status === 404;
  useEffect(() => {
    if (gone && me?.userId) {
      forgetRecentProject(me.userId, organization.scope.scopeId, id);
    }
  }, [gone, me?.userId, organization.scope.scopeId, id]);
  if (gone) {
    return null;
  }
  // While it loads, the name and key it had when opened
  const key = project.data?.key ?? projectKey;
  return (
    <ProjectRow
      organization={organization}
      id={id}
      name={project.data?.name ?? name}
      href={scopeHref({ levelKey: PROJECT_LEVEL, key }, [organization.scope, ...organization.chain], 'issues')}
      projectKey={key}
      collapsed={collapsed}
      onNavigate={onNavigate}
      // Its ••• asks about the project only once the project is known to exist (a deleted one is never asked about)
      confirmed={project.isSuccess}
    />
  );
}

/** A project's row: its avatar and name, selected on all its pages, with its ••• (D11). */
function ProjectRow({
  organization,
  id,
  name,
  href,
  projectKey,
  collapsed,
  onNavigate,
  confirmed = true,
  starred = false,
}: {
  organization: ResolvedScopeDto;
  id: string;
  name: string;
  href: string | null;
  projectKey?: string;
  collapsed: boolean;
  onNavigate?: () => void;
  /** Whether the project is known to exist now (a recent one is, once loaded). */
  confirmed?: boolean;
  /** A starred project shows a small filled star after its name (GU-122). */
  starred?: boolean;
}) {
  return (
    <SidebarLink
      href={href}
      label={name}
      icon={<ScopeAvatar id={id} letters={scopeInitial(name)} size={20} />}
      collapsed={collapsed}
      onNavigate={onNavigate}
      wholeProject
      projectKey={projectKey}
      after={
        starred ? (
          <Box component="span" role="img" aria-label="Starred" sx={{ display: 'inline-flex', color: 'star.main', ml: 0.5, mr: 3 }}>
            <Star size={iconSize.inline - 4} fill="currentColor" />
          </Box>
        ) : undefined
      }
      actions={confirmed ? <ProjectActions organization={organization} id={id} name={name} projectKey={projectKey} onNavigate={onNavigate} /> : undefined}
    />
  );
}

/**
 * A project's ••• in the sidebar, as Jira's: Star project or Remove star for everyone (GU-122), then Project settings
 * only for those who may change the project (D11: `projects.projects.update` there, or `auth.scopes.delegate` in the
 * organization), as Jira shows a space's settings only to its admins.
 */
function ProjectActions({ organization, id, name, projectKey, onNavigate }: { organization: ResolvedScopeDto; id: string; name: string; projectKey?: string; onNavigate?: () => void }) {
  const router = useRouter();
  const [anchor, setAnchor] = useState<HTMLElement | null>(null);
  const [error, setError] = useState<string | null>(null);
  const organizationId = organization.scope.scopeId;
  // GU-122: Star project for everyone, as Jira's; Project settings only for those who may change the project
  const starred = useIsStarred(organizationId, id);
  const toggle = useToggleStar(organizationId);
  const canChange = useCanInProject(id, organization, ProjectPermissionKeys.ProjectsUpdate);
  const settings = projectKey ? scopeHref({ levelKey: PROJECT_LEVEL, key: projectKey }, [organization.scope, ...organization.chain], 'admin/project') : null;
  return (
    <>
      <IconButton size="small" aria-label={`Actions for ${name}`} onClick={(event) => setAnchor(event.currentTarget)}>
        <Ellipsis size={iconSize.inline} />
      </IconButton>
      <Menu anchorEl={anchor} open={anchor !== null} onClose={() => setAnchor(null)} slotProps={{ list: { 'aria-label': `Actions for ${name}`, dense: true } }}>
        <MenuItem
          dense
          onClick={() => {
            setAnchor(null);
            toggle.mutate({ project: { projectId: id, key: projectKey ?? '', name }, star: !starred }, { onError: (e) => setError(starErrorText(e)) });
          }}
        >
          <ListItemText primary={starred ? 'Remove star' : 'Star project'} />
        </MenuItem>
        {canChange && settings && (
          <MenuItem
            dense
            component="a"
            href={settings}
            onClick={(event: MouseEvent<HTMLElement>) => {
              setAnchor(null);
              handlePlainClick(event, () => {
                onNavigate?.();
                void router.navigate({ href: settings });
              });
            }}
          >
            <ListItemText primary="Project settings" />
          </MenuItem>
        )}
      </Menu>
      <Snackbar open={error !== null} autoHideDuration={6000} onClose={() => setError(null)} anchorOrigin={{ vertical: 'bottom', horizontal: 'center' }}>
        <Alert severity="error" variant="filled" onClose={() => setError(null)} sx={{ width: '100%' }}>
          {error}
        </Alert>
      </Snackbar>
    </>
  );
}
