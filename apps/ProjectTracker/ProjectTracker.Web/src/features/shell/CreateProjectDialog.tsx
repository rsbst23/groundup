import Button from '@mui/material/Button';
import Dialog from '@mui/material/Dialog';
import DialogActions from '@mui/material/DialogActions';
import DialogContent from '@mui/material/DialogContent';
import DialogTitle from '@mui/material/DialogTitle';
import Stack from '@mui/material/Stack';
import MenuItem from '@mui/material/MenuItem';
import TextField from '@mui/material/TextField';
import { useMutation, useQueryClient } from '@tanstack/react-query';
import { useRouter } from '@tanstack/react-router';
import { useRef, useState } from 'react';
import { fieldErrorsFor } from '../../api/errors';
import { createProject, ProjectAccessLevel, suggestProjectKey } from '../../api/projects';
import type { ResolvedScopeDto } from '../../api/types';
import { ErrorPanel } from '../../components/ErrorPanel';
import { PROJECT_LEVEL, scopeHref } from '../../routing/addresses';
import { SEARCH_DEBOUNCE_MS, useDebouncedCallback } from '../list/debounce';
import { resetResolvedAddresses } from '../scopes/resolveAddress';
import { projectsKey } from './projectsQuery';
import { projectAccessHelp, projectAccessLabel } from './projectAccessText';
import { keyProblem } from './projectKey';

/** The API's limits (ProjectDtoValidator). */
const NAME_MAX = 200;
const DESCRIPTION_MAX = 1000;
const FIELDS = ['name', 'key', 'description', 'accessLevel'] as const;
const ACCESS_LEVELS = [ProjectAccessLevel.Private, ProjectAccessLevel.Limited, ProjectAccessLevel.Open];

interface CreateProjectDialogProps {
  organization: ResolvedScopeDto;
  onClose: () => void;
}

/**
 * Creates a project in the organization (GU-113): a name, a key the app suggests from it (made unique in
 * the organization) that the person can change, a description, and who in the organization can open it
 * (Private unless chosen otherwise). The creator becomes its Project Admin and the app takes them to the
 * project. Mounted only while open, so each opening starts empty.
 */
export function CreateProjectDialog({ organization, onClose }: CreateProjectDialogProps) {
  const router = useRouter();
  const queryClient = useQueryClient();
  const [name, setName] = useState('');
  const [key, setKey] = useState('');
  const [description, setDescription] = useState('');
  const [accessLevel, setAccessLevel] = useState<ProjectAccessLevel>(ProjectAccessLevel.Private);
  // Once the person types a key, suggestions no longer replace it (a ref: the suggestion arrives later)
  const keyEdited = useRef(false);
  const suggest = useDebouncedCallback((value: string) => {
    if (value.trim() === '') {
      setKey('');
      return;
    }
    suggestProjectKey(value.trim())
      .then((suggested) => setKey((current) => (keyEdited.current ? current : suggested)))
      .catch(() => undefined);
  }, SEARCH_DEBOUNCE_MS);
  const create = useMutation({
    mutationFn: () => createProject({ name: name.trim(), key, description: description.trim() || null, accessLevel }),
    onSuccess: async (project) => {
      await queryClient.invalidateQueries({ queryKey: projectsKey });
      await queryClient.invalidateQueries({ queryKey: ['scopes'] });
      // A key freed by a deleted project may be this one: answers kept for the old project must not be reused
      resetResolvedAddresses(queryClient);
      onClose();
      const href = scopeHref({ levelKey: PROJECT_LEVEL, key: project.key }, [organization.scope, ...organization.chain], 'issues');
      if (href) {
        await router.navigate({ href });
      }
    },
  });
  const problem = keyProblem(key);
  const { byField } = fieldErrorsFor(create.error, FIELDS);
  const ready = name.trim() !== '' && problem === null;
  return (
    <Dialog open onClose={create.isPending ? undefined : onClose} fullWidth maxWidth="sm" aria-labelledby="create-project-title">
      <form
        onSubmit={(event) => {
          event.preventDefault();
          if (ready) {
            create.mutate();
          }
        }}
      >
        <DialogTitle id="create-project-title">Create project</DialogTitle>
        <DialogContent>
          <Stack spacing={2} sx={{ mt: 1 }}>
            <TextField
              label="Project name"
              size="small"
              autoFocus
              value={name}
              onChange={(event) => {
                create.reset();
                setName(event.target.value);
                if (!keyEdited.current) {
                  suggest.call(event.target.value);
                }
              }}
              error={Boolean(byField.name)}
              helperText={byField.name ?? 'Unique in the organization, ignoring case.'}
              slotProps={{ htmlInput: { maxLength: NAME_MAX } }}
            />
            <TextField
              label="Key"
              size="small"
              value={key}
              onChange={(event) => {
                create.reset();
                keyEdited.current = true;
                setKey(event.target.value.toUpperCase());
              }}
              error={Boolean(byField.key) || (name.trim() !== '' && problem !== null)}
              helperText={
                byField.key ?? (problem && name.trim() !== '' ? problem : `In addresses: …/projects/${key || 'KEY'}. Unique in the organization.`)
              }
              slotProps={{ htmlInput: { maxLength: 10 } }}
            />
            <TextField
              label="Description (optional)"
              size="small"
              multiline
              minRows={2}
              value={description}
              onChange={(event) => {
                create.reset();
                setDescription(event.target.value);
              }}
              error={Boolean(byField.description)}
              helperText={byField.description}
              slotProps={{ htmlInput: { maxLength: DESCRIPTION_MAX } }}
            />
            <TextField
              select
              label="Access"
              size="small"
              value={String(accessLevel)}
              onChange={(event) => {
                create.reset();
                setAccessLevel(Number(event.target.value) as ProjectAccessLevel);
              }}
              error={Boolean(byField.accessLevel)}
              helperText={byField.accessLevel ?? projectAccessHelp(accessLevel)}
            >
              {ACCESS_LEVELS.map((level) => (
                <MenuItem key={level} value={String(level)}>
                  {projectAccessLabel(level)}
                </MenuItem>
              ))}
            </TextField>
            {create.isError && <ErrorPanel error={create.error} title="Could not create the project" placedFields={FIELDS} />}
          </Stack>
        </DialogContent>
        <DialogActions>
          <Button onClick={onClose} disabled={create.isPending}>
            Cancel
          </Button>
          <Button type="submit" variant="contained" disabled={!ready} loading={create.isPending}>
            Create
          </Button>
        </DialogActions>
      </form>
    </Dialog>
  );
}
