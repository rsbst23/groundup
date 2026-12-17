import Alert from '@mui/material/Alert';
import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import MenuItem from '@mui/material/MenuItem';
import Paper from '@mui/material/Paper';
import Stack from '@mui/material/Stack';
import TextField from '@mui/material/TextField';
import Tooltip from '@mui/material/Tooltip';
import Typography from '@mui/material/Typography';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useRouter } from '@tanstack/react-router';
import { useState } from 'react';
import { fieldErrorsFor } from '../../api/errors';
import { ProjectAccessLevel, updateProject, type ProjectDto } from '../../api/projects';
import type { ResolvedScopeDto } from '../../api/types';
import { ErrorPanel } from '../../components/ErrorPanel';
import { PROJECT_LEVEL, scopeHref } from '../../routing/addresses';
import { AdminLink } from '../../routing/adminLinks';
import { missingPermissionText, PermissionKeys, ProjectPermissionKeys } from '../access/permissions';
import { implicitRoleQueryOptions, scopeAccessKey } from '../scopeAccess/scopeAccessQuery';
import { membersKey, rolesKey } from '../members/membersQuery';
import { resetResolvedAddresses } from '../scopes/resolveAddress';
import { onSessionRefreshed } from '../session/sessionQuery';
import { DeleteProjectDialog } from './DeleteProjectDialog';
import { accessLevelOfRole, projectAccessHelp, projectAccessLabel } from './projectAccessText';
import { keyProblem } from './projectKey';
import { projectQueryOptions, projectsKey } from './projectsQuery';
import { useProjectCan } from './useProjectCan';

const NAME_MAX = 200;
const DESCRIPTION_MAX = 1000;
const ACCESS_LEVELS = [ProjectAccessLevel.Private, ProjectAccessLevel.Limited, ProjectAccessLevel.Open];

interface ProjectDetailsPageProps {
  project: ResolvedScopeDto;
  organization: ResolvedScopeDto;
}

/**
 * A project's settings (GU-113), as Jira's: its details (name, key, description), who in the organization can
 * open it (the access level), its people, and deleting it. Each section is enabled by the permission it
 * needs; the API decides.
 */
export function ProjectDetailsPage({ project, organization }: ProjectDetailsPageProps) {
  const id = project.scope.scopeId;
  const data = useQuery(projectQueryOptions(id));
  if (data.isError) {
    return <ErrorPanel error={data.error} title="Could not load the project" />;
  }
  if (!data.isSuccess) {
    return null;
  }
  return (
    <Stack spacing={3}>
      <Typography variant="h5" component="h2">
        Details of {data.data.name}
      </Typography>
      <DetailsSection key={`${data.data.name}|${data.data.key}|${data.data.description ?? ''}`} data={data.data} project={project} organization={organization} />
      <AccessSection data={data.data} project={project} organization={organization} />
      <PeopleSection organization={organization} />
      <DangerSection data={data.data} project={project} organization={organization} />
    </Stack>
  );
}

interface SectionProps {
  data: ProjectDto;
  project: ResolvedScopeDto;
  organization: ResolvedScopeDto;
}

function DetailsSection({ data, project, organization }: SectionProps) {
  const router = useRouter();
  const queryClient = useQueryClient();
  const canUpdate = useProjectCan(project, organization, ProjectPermissionKeys.ProjectsUpdate);
  const [name, setName] = useState(data.name);
  const [key, setKey] = useState(data.key ?? '');
  const [description, setDescription] = useState(data.description ?? '');
  const save = useMutation({
    mutationFn: () => updateProject(data.id, { name: name.trim(), key, description: description.trim() || null }),
    onSuccess: async (saved) => {
      await queryClient.invalidateQueries({ queryKey: projectsKey });
      await queryClient.invalidateQueries({ queryKey: ['scopes'] });
      if (saved.key && saved.key !== data.key) {
        // The old key still finds the project, but this tab goes to the address with the new one
        resetResolvedAddresses(queryClient);
        const href = scopeHref({ levelKey: PROJECT_LEVEL, key: saved.key }, [organization.scope, ...organization.chain], 'admin/project');
        if (href) {
          await router.navigate({ href, replace: true });
        }
      }
    },
  });
  const problem = keyProblem(key);
  const changed = name.trim() !== data.name || key !== (data.key ?? '') || (description.trim() || null) !== (data.description ?? null);
  const { byField } = fieldErrorsFor(save.error, ['name', 'key', 'description'] as const);
  const keyChanges = key !== (data.key ?? '');
  return (
    <Paper
      component="form"
      aria-label="Details"
      sx={{ p: 3 }}
      onSubmit={(event: React.FormEvent) => {
        event.preventDefault();
        if (changed && problem === null && name.trim() !== '') {
          save.mutate();
        }
      }}
    >
      <Stack spacing={2}>
        <Typography variant="h6" component="h3">
          Details
        </Typography>
        <TextField
          label="Project name"
          size="small"
          value={name}
          disabled={!canUpdate}
          onChange={(event) => {
            save.reset();
            setName(event.target.value);
          }}
          error={Boolean(byField.name)}
          helperText={byField.name ?? 'Unique in the organization, ignoring case.'}
          slotProps={{ htmlInput: { maxLength: NAME_MAX } }}
        />
        <TextField
          label="Key"
          size="small"
          value={key}
          disabled={!canUpdate}
          onChange={(event) => {
            save.reset();
            setKey(event.target.value.toUpperCase());
          }}
          error={Boolean(byField.key) || problem !== null}
          helperText={
            byField.key ??
            problem ??
            (keyChanges
              ? 'Links with the old key keep working and open the project with the new one. The old key cannot be used by another project.'
              : `In addresses: …/projects/${key}.`)
          }
          slotProps={{ htmlInput: { maxLength: 10 } }}
        />
        <TextField
          label="Description (optional)"
          size="small"
          multiline
          minRows={2}
          value={description}
          disabled={!canUpdate}
          onChange={(event) => {
            save.reset();
            setDescription(event.target.value);
          }}
          error={Boolean(byField.description)}
          helperText={byField.description}
          slotProps={{ htmlInput: { maxLength: DESCRIPTION_MAX } }}
        />
        {save.isError && <ErrorPanel error={save.error} title="Could not save the details" placedFields={['name', 'key', 'description']} />}
        <Box>
          {canUpdate ? (
            <Button type="submit" variant="contained" disabled={!changed || problem !== null || name.trim() === ''} loading={save.isPending}>
              Save details
            </Button>
          ) : (
            <Tooltip title={missingPermissionText(ProjectPermissionKeys.ProjectsUpdate)}>
              <span>
                <Button variant="contained" disabled>
                  Save details
                </Button>
              </span>
            </Tooltip>
          )}
        </Box>
      </Stack>
    </Paper>
  );
}

function AccessSection({ data, project, organization }: SectionProps) {
  const queryClient = useQueryClient();
  const canUpdate = useProjectCan(project, organization, ProjectPermissionKeys.ProjectsUpdate);
  const canGiveRoles = useProjectCan(project, organization, PermissionKeys.RolesAssign);
  const implicit = useQuery(implicitRoleQueryOptions({ levelKey: PROJECT_LEVEL, scopeId: data.id }));
  const current = accessLevelOfRole(implicit.data?.roleName);
  const [chosen, setChosen] = useState<ProjectAccessLevel | 'custom' | null>(null);
  const shown = chosen ?? current;
  const save = useMutation({
    mutationFn: () =>
      updateProject(data.id, { name: data.name, key: data.key ?? undefined, description: data.description, accessLevel: shown as ProjectAccessLevel }),
    onSuccess: async () => {
      setChosen(null);
      await Promise.all([
        queryClient.invalidateQueries({ queryKey: projectsKey }),
        queryClient.invalidateQueries({ queryKey: scopeAccessKey }),
        queryClient.invalidateQueries({ queryKey: ['scopes'] }),
        queryClient.invalidateQueries({ queryKey: rolesKey }),
        queryClient.invalidateQueries({ queryKey: membersKey }),
        onSessionRefreshed(queryClient),
      ]);
    },
  });
  const enabled = canUpdate && canGiveRoles;
  const reason = !canUpdate
    ? missingPermissionText(ProjectPermissionKeys.ProjectsUpdate)
    : !canGiveRoles
      ? `Changing who can open the project also needs ${PermissionKeys.RolesAssign}: it gives a role to the organization's members`
      : null;
  return (
    <Paper component="section" aria-label="Access" sx={{ p: 3 }}>
      <Stack spacing={2}>
        <Typography variant="h6" component="h3">
          Access
        </Typography>
        <Typography variant="body2" color="text.secondary">
          Who in {organization.scope.name} can open this project, without being listed on its Members page. Tenant Admins can always open it.
        </Typography>
        {current === 'custom' && (
          <Alert severity="info">
            The members of {organization.scope.name} hold the role {implicit.data?.roleName} here (set on the Access page). Choose a level to replace it.
          </Alert>
        )}
        <TextField
          select
          label="Who can open the project"
          size="small"
          value={String(shown)}
          disabled={!enabled || !implicit.isSuccess}
          onChange={(event) => setChosen(event.target.value === 'custom' ? 'custom' : (Number(event.target.value) as ProjectAccessLevel))}
          helperText={shown === 'custom' ? 'A role of its own.' : projectAccessHelp(shown)}
        >
          {current === 'custom' && <MenuItem value="custom">{`Custom: ${implicit.data?.roleName ?? ''}`}</MenuItem>}
          {ACCESS_LEVELS.map((level) => (
            <MenuItem key={level} value={String(level)}>
              {projectAccessLabel(level)}
            </MenuItem>
          ))}
        </TextField>
        {reason && <Alert severity="info">{reason}.</Alert>}
        {save.isError && <ErrorPanel error={save.error} title="Could not change the access" />}
        <Box>
          <Button variant="contained" disabled={!enabled || shown === current || shown === 'custom'} loading={save.isPending} onClick={() => save.mutate()}>
            Save access
          </Button>
        </Box>
      </Stack>
    </Paper>
  );
}

function PeopleSection({ organization }: { organization: ResolvedScopeDto }) {
  return (
    <Paper component="section" aria-label="People" sx={{ p: 3 }}>
      <Stack spacing={1}>
        <Typography variant="h6" component="h3">
          People
        </Typography>
        <Typography variant="body2" color="text.secondary">
          The people who have a role in this project, and their roles, are on the{' '}
          <AdminLink page="members">Members page</AdminLink>. Members of {organization.scope.name} may also hold the role the access level
          gives, without being listed there.
        </Typography>
      </Stack>
    </Paper>
  );
}

function DangerSection({ data, project, organization }: SectionProps) {
  const canDelete = useProjectCan(project, organization, ProjectPermissionKeys.ProjectsDelete);
  const [open, setOpen] = useState(false);
  return (
    <Paper component="section" aria-label="Delete" sx={{ p: 3, borderColor: 'error.main', borderStyle: 'solid', borderWidth: 1 }}>
      <Stack spacing={1.5} sx={{ alignItems: 'flex-start' }}>
        <Typography variant="h6" component="h3" color="error">
          Delete project
        </Typography>
        <Typography variant="body2" color="text.secondary">
          Deletes the project with its members, roles and settings. You confirm by typing its key.
        </Typography>
        {canDelete ? (
          <Button color="error" variant="outlined" onClick={() => setOpen(true)}>
            Delete project…
          </Button>
        ) : (
          <Tooltip title={missingPermissionText(ProjectPermissionKeys.ProjectsDelete)}>
            <span>
              <Button color="error" variant="outlined" disabled>
                Delete project…
              </Button>
            </span>
          </Tooltip>
        )}
      </Stack>
      {open && <DeleteProjectDialog project={{ id: data.id, name: data.name, key: data.key ?? '' }} organization={organization} onClose={() => setOpen(false)} />}
    </Paper>
  );
}
