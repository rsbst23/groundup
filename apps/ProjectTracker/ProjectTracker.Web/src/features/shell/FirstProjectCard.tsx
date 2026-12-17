import Paper from '@mui/material/Paper';
import Stack from '@mui/material/Stack';
import Typography from '@mui/material/Typography';
import { useQuery } from '@tanstack/react-query';
import type { ResolvedScopeDto } from '../../api/types';
import { CreateProjectButton } from './CreateProjectButton';
import { useCanCreateProject } from './useCanCreateProject';
import { projectsPageQueryOptions } from './projectsQuery';

/**
 * The first screen of an organization with no projects yet (GU-113): "Create your first project" for
 * someone who may create one, "No projects yet" with no button for someone who may not. Nothing once
 * the person can open a project (or while the list loads).
 */
export function FirstProjectCard({ organization }: { organization: ResolvedScopeDto }) {
  const projects = useQuery(projectsPageQueryOptions(organization.scope.scopeId, 1, 1, ''));
  const canCreate = useCanCreateProject(organization);
  if (!projects.isSuccess || projects.data.totalRecords > 0) {
    return null;
  }
  return (
    <Paper sx={{ p: 3, mb: 3 }}>
      <Stack spacing={1.5} sx={{ alignItems: 'flex-start' }}>
        <Typography variant="h5" component="h2">
          {canCreate ? 'Create your first project' : 'No projects yet'}
        </Typography>
        <Typography color="text.secondary">
          {canCreate
            ? 'A project holds a team’s work. Create one, then invite the people who work in it.'
            : `There are no projects you can open in ${organization.scope.name}. Ask an administrator to create one or to add you to one.`}
        </Typography>
        {canCreate && <CreateProjectButton organization={organization} variant="contained" label="Create your first project" />}
      </Stack>
    </Paper>
  );
}
