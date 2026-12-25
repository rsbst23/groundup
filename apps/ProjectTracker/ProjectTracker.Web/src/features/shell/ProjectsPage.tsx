import Button from '@mui/material/Button';
import List from '@mui/material/List';
import ListItem from '@mui/material/ListItem';
import ListItemButton from '@mui/material/ListItemButton';
import ListItemText from '@mui/material/ListItemText';
import Paper from '@mui/material/Paper';
import Stack from '@mui/material/Stack';
import TextField from '@mui/material/TextField';
import Typography from '@mui/material/Typography';
import { useInfiniteQuery } from '@tanstack/react-query';
import { useRouter } from '@tanstack/react-router';
import { useState } from 'react';
import { listProjects } from '../../api/projects';
import type { ResolvedScopeDto } from '../../api/types';
import { ErrorPanel } from '../../components/ErrorPanel';
import { PROJECT_LEVEL, scopeHref } from '../../routing/addresses';
import { SEARCH_DEBOUNCE_MS, useDebouncedCallback } from '../list/debounce';
import { handlePlainClick } from '../scopes/scopeHref';
import { StarButton } from '../stars/StarButton';
import { CreateProjectButton } from './CreateProjectButton';
import { projectAccessLabel } from './projectAccessText';
import { projectsKey } from './projectsQuery';

const PAGE_SIZE = 50;

/**
 * The organization's projects (GU-113): the ones the person can open (every one for an admin), found by
 * name or key, with their access level, and Create project. The sidebar's View all and the gear's
 * Projects open it.
 */
export function ProjectsPage({ organization, initialSearch = '' }: { organization: ResolvedScopeDto; initialSearch?: string }) {
  const router = useRouter();
  const chain = [organization.scope, ...organization.chain];
  const [search, setSearch] = useState(initialSearch);
  const [term, setTerm] = useState(initialSearch);
  const debounced = useDebouncedCallback((value: string) => setTerm(value), SEARCH_DEBOUNCE_MS);
  const projects = useInfiniteQuery({
    queryKey: [...projectsKey, organization.scope.scopeId, 'list', term] as const,
    queryFn: ({ pageParam, signal }) => listProjects(pageParam, PAGE_SIZE, term, signal),
    initialPageParam: 1,
    getNextPageParam: (last) => (last.pageNumber * last.pageSize < last.totalRecords ? last.pageNumber + 1 : undefined),
  });
  const rows = projects.data?.pages.flatMap((p) => p.items) ?? [];
  const total = projects.data?.pages[0]?.totalRecords ?? 0;
  return (
    <Paper sx={{ p: 3 }}>
      <Stack spacing={2}>
        <Stack direction="row" sx={{ alignItems: 'center', justifyContent: 'space-between' }}>
          <Typography variant="h5" component="h1">
            {`Projects in ${organization.scope.name}`}
          </Typography>
          <CreateProjectButton organization={organization} variant="contained" size="small" />
        </Stack>
        <Typography variant="body2" color="text.secondary">
          The projects you can open. Search by name or key.
        </Typography>
        <TextField
          size="small"
          label="Search"
          value={search}
          onChange={(event) => {
            setSearch(event.target.value);
            debounced.call(event.target.value);
          }}
          sx={{ maxWidth: 360 }}
        />
        {projects.isError && <ErrorPanel error={projects.error} title="Could not load the projects" />}
        {projects.isSuccess && rows.length === 0 && (
          <Typography color="text.secondary">{term ? 'Nothing matches.' : 'No projects yet.'}</Typography>
        )}
        <List dense aria-label="Projects">
          {rows.map((project) => {
            const href = scopeHref({ levelKey: PROJECT_LEVEL, key: project.key }, chain, 'issues');
            return (
              // GU-122: each row's star sits beside its link, so the link stays one link
              <ListItem
                key={project.id}
                disablePadding
                secondaryAction={
                  <StarButton
                    organizationId={organization.scope.scopeId}
                    project={{ projectId: project.id, key: project.key ?? '', name: project.name }}
                    naming="named"
                    size="inline"
                  />
                }
              >
                <ListItemButton
                  component="a"
                  disabled={href === null}
                  href={href ? router.buildLocation({ to: href }).publicHref : undefined}
                  onClick={(event: React.MouseEvent<HTMLElement>) => href && handlePlainClick(event, () => void router.navigate({ href }))}
                >
                  <ListItemText
                    primary={project.name}
                    secondary={`${project.key ?? ''} · ${projectAccessLabel(project.accessLevel)}${project.description ? ` · ${project.description}` : ''}`}
                  />
                </ListItemButton>
              </ListItem>
            );
          })}
        </List>
        {projects.hasNextPage && (
          <Button sx={{ alignSelf: 'flex-start' }} loading={projects.isFetchingNextPage} onClick={() => void projects.fetchNextPage()}>
            Show more ({(total - rows.length).toLocaleString()} more)
          </Button>
        )}
      </Stack>
    </Paper>
  );
}
