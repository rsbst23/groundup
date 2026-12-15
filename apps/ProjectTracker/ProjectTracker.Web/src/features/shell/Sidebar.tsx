import List from '@mui/material/List';
import ListItemButton from '@mui/material/ListItemButton';
import ListItemText from '@mui/material/ListItemText';
import ListSubheader from '@mui/material/ListSubheader';
import TextField from '@mui/material/TextField';
import Typography from '@mui/material/Typography';
import { keepPreviousData, useQuery } from '@tanstack/react-query';
import { useRouter, useRouterState } from '@tanstack/react-router';
import { useState } from 'react';
import { listScopeChildren } from '../../api/scopes';
import type { ResolvedScopeDto } from '../../api/types';
import { PROJECT_LEVEL, scopeHref } from '../../routing/addresses';
import { SEARCH_DEBOUNCE_MS, useDebouncedCallback } from '../list/debounce';
import { handlePlainClick } from '../scopes/scopeHref';

/** How many projects the sidebar lists before View all. */
export const SIDEBAR_PROJECTS = 20;

interface SidebarProps {
  organization: ResolvedScopeDto;
}

/**
 * The sidebar (GU-117, D6): work, no administration. For you, Recent and Starred (placeholders until
 * their stories), and the projects the person can open in the organization, searchable by name or key.
 */
export function Sidebar({ organization }: SidebarProps) {
  const [search, setSearch] = useState('');
  const [term, setTerm] = useState('');
  const debounced = useDebouncedCallback((value: string) => setTerm(value), SEARCH_DEBOUNCE_MS);
  const projects = useQuery({
    queryKey: ['scopes', 'sidebar-projects', organization.scope, term] as const,
    queryFn: ({ signal }) => listScopeChildren(organization.scope, PROJECT_LEVEL, 1, SIDEBAR_PROJECTS, signal, term),
    placeholderData: keepPreviousData,
  });
  const chain = [organization.scope, ...organization.chain];
  const at = (page: string) => scopeHref(organization.scope, organization.chain, page);
  const rows = projects.data?.items ?? [];
  const total = projects.data?.totalRecords ?? 0;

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
      {rows.map((project) => (
        <SidebarLink key={project.scopeId} href={scopeHref(project, chain, 'issues')} label={project.name} secondary={project.key ?? undefined} wholeProject />
      ))}
      {projects.isSuccess && rows.length === 0 && (
        <Typography variant="body2" color="text.secondary" sx={{ px: 2 }}>
          {term ? 'No project matches.' : 'No projects yet.'}
        </Typography>
      )}
      <SidebarLink href={at('projects')} label={total > rows.length ? `View all (${total.toLocaleString()})` : 'View all'} />
    </List>
  );
}

function SidebarLink({ href, label, secondary, wholeProject = false }: { href: string | null; label: string; secondary?: string; wholeProject?: boolean }) {
  const router = useRouter();
  const pathname = useRouterState({ select: (s) => s.location.pathname });
  if (href === null) {
    return null;
  }
  const location = router.buildLocation({ to: href });
  return (
    <ListItemButton
      component="a"
      href={location.publicHref}
      // A project's link stays selected on all of its pages
      selected={pathname === location.pathname || (wholeProject && pathname.startsWith(`${location.pathname.replace(/\/issues$/, '')}/`))}
      onClick={(event: React.MouseEvent<HTMLElement>) => handlePlainClick(event, () => void router.navigate({ href }))}
    >
      <ListItemText primary={label} secondary={secondary} />
    </ListItemButton>
  );
}
