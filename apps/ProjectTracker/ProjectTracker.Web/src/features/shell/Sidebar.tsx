import List from '@mui/material/List';
import ListItemButton from '@mui/material/ListItemButton';
import ListItemText from '@mui/material/ListItemText';
import ListSubheader from '@mui/material/ListSubheader';
import TextField from '@mui/material/TextField';
import Typography from '@mui/material/Typography';
import { useQuery } from '@tanstack/react-query';
import { useRouter, useRouterState } from '@tanstack/react-router';
import { useEffect, useState } from 'react';
import type { ResolvedScopeDto } from '../../api/types';
import { PROJECT_LEVEL, scopeHref } from '../../routing/addresses';
import { SEARCH_DEBOUNCE_MS, useDebouncedCallback } from '../list/debounce';
import { ApiError } from '../../api/errors';
import { handlePlainClick } from '../scopes/scopeHref';
import { useSession } from '../session/sessionQuery';
import { CreateProjectButton } from './CreateProjectButton';
import { projectQueryOptions, projectsPageQueryOptions } from './projectsQuery';
import { forgetRecentProject, MAX_RECENT_PROJECTS, useRecentProjects, type RecentProject } from './recentProjects';

/** How many projects a sidebar search lists before View all. */
export const SIDEBAR_PROJECTS = 20;

interface SidebarProps {
  organization: ResolvedScopeDto;
}

/**
 * The sidebar (GU-117, D6): work, no administration. For you, Recent and Starred (placeholders until
 * their stories), and Projects (GU-113): the ones the person opened last, as Jira's sidebar (the first
 * five they can open until they have opened any), a search by name or key, Create project and View all.
 */
export function Sidebar({ organization }: SidebarProps) {
  const [search, setSearch] = useState('');
  const [term, setTerm] = useState('');
  const debounced = useDebouncedCallback((value: string) => setTerm(value), SEARCH_DEBOUNCE_MS);
  const { me } = useSession();
  const recent = useRecentProjects(me?.userId, organization.scope.scopeId);
  const searching = term.trim() !== '';
  const projects = useQuery(projectsPageQueryOptions(organization.scope.scopeId, 1, searching ? SIDEBAR_PROJECTS : MAX_RECENT_PROJECTS, term));
  const chain = [organization.scope, ...organization.chain];
  const at = (page: string) => scopeHref(organization.scope, organization.chain, page);
  const rows = projects.data?.items ?? [];
  const total = projects.data?.totalRecords ?? 0;
  const showRecent = !searching && recent.length > 0;
  return (
    <List component="nav" aria-label="Work" dense>
      <SidebarLink href={at('for-you')} label="For you" />
      <SidebarLink href={at('recent')} label="Recent" />
      <SidebarLink href={at('starred')} label="Starred" />
      <ListSubheader>Projects</ListSubheader>
      <TextField
        size="small"
        placeholder="Find a project"
        slotProps={{ htmlInput: { 'aria-label': 'Find a project' } }}
        value={search}
        onChange={(event) => {
          setSearch(event.target.value);
          debounced.call(event.target.value);
        }}
        sx={{ mx: 2, mb: 1, width: 'calc(100% - 32px)' }}
      />
      {showRecent
        ? recent.map((project) => <RecentProjectLink key={project.id} organization={organization} recent={project} userId={me?.userId} />)
        : rows.map((project) => (
            <SidebarLink
              key={project.id}
              href={scopeHref({ levelKey: PROJECT_LEVEL, key: project.key }, chain, 'issues')}
              label={project.name}
              secondary={project.key ?? undefined}
              wholeProject
            />
          ))}
      {!showRecent && projects.isSuccess && rows.length === 0 && (
        <Typography variant="body2" color="text.secondary" sx={{ px: 2 }}>
          {searching ? 'No project matches.' : 'No projects yet.'}
        </Typography>
      )}
      <SidebarLink href={at('projects')} label={total > 0 ? `View all projects (${total.toLocaleString()})` : 'View all projects'} />
      <ListItemText sx={{ px: 2, pt: 1 }} primary={<CreateProjectButton organization={organization} size="small" variant="outlined" />} />
    </List>
  );
}

/**
 * A recent project's link (GU-113). The project is asked for by its id, so a key changed or reused since is
 * no problem: the link shows the name and key the server says now. One the person can no longer open, or that
 * was deleted (404), is left out and forgotten.
 */
function RecentProjectLink({ organization, recent, userId }: { organization: ResolvedScopeDto; recent: RecentProject; userId: string | undefined }) {
  const project = useQuery(projectQueryOptions(recent.id));
  const gone = project.error instanceof ApiError && project.error.status === 404;
  useEffect(() => {
    if (gone && userId) {
      forgetRecentProject(userId, organization.scope.scopeId, recent.id);
    }
  }, [gone, userId, organization.scope.scopeId, recent.id]);
  if (gone) {
    return null;
  }
  // While it loads, the name and key it had when opened
  const key = project.data?.key ?? recent.key;
  return (
    <SidebarLink
      href={scopeHref({ levelKey: PROJECT_LEVEL, key }, [organization.scope, ...organization.chain], 'issues')}
      label={project.data?.name ?? recent.name}
      secondary={key}
      wholeProject
      projectKey={key}
    />
  );
}
function SidebarLink({
  href,
  label,
  secondary,
  wholeProject = false,
  projectKey,
}: {
  href: string | null;
  label: string;
  secondary?: string;
  wholeProject?: boolean;
  /** The project's key: its issues' own pages select it too. */
  projectKey?: string;
}) {
  const router = useRouter();
  const pathname = useRouterState({ select: (s) => s.location.pathname });
  if (href === null) {
    return null;
  }
  const location = router.buildLocation({ to: href });
  // GU-92: an issue's own page (/{slug}/browse/WEB-12) is one of its project's pages
  const [, organization, page, issueKey] = pathname.split('/');
  const onItsIssue =
    projectKey !== undefined && page === 'browse' && organization === location.pathname.split('/')[1] && Boolean(issueKey?.toUpperCase().startsWith(`${projectKey}-`));
  return (
    <ListItemButton
      component="a"
      href={location.publicHref}
      // A project's link stays selected on all of its pages
      selected={pathname === location.pathname || onItsIssue || (wholeProject && pathname.startsWith(`${location.pathname.replace(/\/issues$/, '')}/`))}
      onClick={(event: React.MouseEvent<HTMLElement>) => handlePlainClick(event, () => void router.navigate({ href }))}
    >
      <ListItemText primary={label} secondary={secondary} />
    </ListItemButton>
  );
}
