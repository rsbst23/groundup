import Link from '@mui/material/Link';
import List from '@mui/material/List';
import ListItem from '@mui/material/ListItem';
import ListItemButton from '@mui/material/ListItemButton';
import ListItemIcon from '@mui/material/ListItemIcon';
import ListItemText from '@mui/material/ListItemText';
import Paper from '@mui/material/Paper';
import Stack from '@mui/material/Stack';
import Typography from '@mui/material/Typography';
import { useQuery } from '@tanstack/react-query';
import { useRouter } from '@tanstack/react-router';
import type { MouseEvent } from 'react';
import type { ResolvedScopeDto } from '../../api/types';
import { ErrorPanel } from '../../components/ErrorPanel';
import { PROJECT_LEVEL, scopeHref } from '../../routing/addresses';
import { handlePlainClick } from '../scopes/scopeHref';
import { scopeInitial } from '../shell/identity';
import { ScopeAvatar } from '../shell/ScopeAvatar';
import { StarButton } from './StarButton';
import { starredProjectsQueryOptions } from './starsQuery';

/** What the page says. Kept in one place, ready for localization. */
const TEXT = {
  title: 'Starred',
  empty: 'Projects you star show here. Star a project from its header or its ••• menu.',
  viewAll: 'View all projects',
  loading: 'Loading your starred projects…',
  loadError: 'Could not load your starred projects',
};

/**
 * The Starred page (GU-122, Requirement 4), as Jira's: the projects the person starred, oldest star first, each a link to
 * its issues with a button to remove the star.
 */
export function StarredPage({ organization }: { organization: ResolvedScopeDto }) {
  const router = useRouter();
  const stars = useQuery(starredProjectsQueryOptions(organization.scope.scopeId));
  const chain = [organization.scope, ...organization.chain];
  const allProjects = scopeHref(organization.scope, organization.chain, 'projects');
  const go = (href: string) => (event: MouseEvent<HTMLElement>) => handlePlainClick(event, () => void router.navigate({ href }));

  return (
    <Paper sx={{ p: 3 }} component="section" aria-labelledby="starred-title">
      <Stack spacing={2}>
        <Typography id="starred-title" variant="h5" component="h1">
          {TEXT.title}
        </Typography>
        {stars.isError && <ErrorPanel error={stars.error} title={TEXT.loadError} />}
        {stars.isPending && (
          <Typography variant="body2" color="text.secondary">
            {TEXT.loading}
          </Typography>
        )}
        {stars.isSuccess && stars.data.length === 0 && (
          <Stack spacing={1} sx={{ alignItems: 'flex-start' }}>
            <Typography variant="body2" color="text.secondary">
              {TEXT.empty}
            </Typography>
            {allProjects && (
              <Link href={router.buildLocation({ to: allProjects }).publicHref} variant="body2" onClick={go(allProjects)}>
                {TEXT.viewAll}
              </Link>
            )}
          </Stack>
        )}
        {stars.isSuccess && stars.data.length > 0 && (
          <List dense aria-label="Starred projects">
            {stars.data.map((star) => {
              const href = scopeHref({ levelKey: PROJECT_LEVEL, key: star.key }, chain, 'issues');
              return (
                <ListItem
                  key={star.projectId}
                  disablePadding
                  secondaryAction={<StarButton organizationId={organization.scope.scopeId} project={star} naming="named" size="inline" />}
                >
                  <ListItemButton
                    component="a"
                    disabled={href === null}
                    href={href ? router.buildLocation({ to: href }).publicHref : undefined}
                    onClick={(event: MouseEvent<HTMLElement>) => href && go(href)(event)}
                  >
                    <ListItemIcon sx={{ minWidth: 36 }}>
                      <ScopeAvatar id={star.projectId} letters={scopeInitial(star.name)} size={24} />
                    </ListItemIcon>
                    <ListItemText primary={star.name} secondary={star.key} slotProps={{ secondary: { sx: { fontFamily: 'fontFamilyMono' } } }} />
                  </ListItemButton>
                </ListItem>
              );
            })}
          </List>
        )}
      </Stack>
    </Paper>
  );
}
