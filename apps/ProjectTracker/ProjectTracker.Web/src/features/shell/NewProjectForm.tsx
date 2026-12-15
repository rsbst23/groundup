import Button from '@mui/material/Button';
import Stack from '@mui/material/Stack';
import TextField from '@mui/material/TextField';
import { useMutation, useQueryClient } from '@tanstack/react-query';
import { useRouter } from '@tanstack/react-router';
import { useRef, useState } from 'react';
import type { ResolvedScopeDto } from '../../api/types';
import { createWorkspace, suggestWorkspaceKey } from '../../api/workspaces';
import { ErrorPanel } from '../../components/ErrorPanel';
import { PROJECT_LEVEL, scopeHref } from '../../routing/addresses';
import { SEARCH_DEBOUNCE_MS, useDebouncedCallback } from '../list/debounce';
import { keyProblem } from './projectKey';

/** The project name's limit (the API's validator). */
const NAME_MAX = 200;

interface NewProjectFormProps {
  organization: ResolvedScopeDto;
  onDone?: () => void;
}

/**
 * Creates a project in the organization (GU-117): a name, and a key the app suggests from it (made
 * unique in the organization) that the person can change before saving; fixed once created. The
 * creator becomes its admin and the app takes them there.
 */
export function NewProjectForm({ organization, onDone }: NewProjectFormProps) {
  const router = useRouter();
  const queryClient = useQueryClient();
  const [name, setName] = useState('');
  const [key, setKey] = useState('');
  // Once the person types a key, suggestions no longer replace it (a ref: the suggestion arrives later)
  const keyEdited = useRef(false);

  const suggest = useDebouncedCallback((value: string) => {
    if (value.trim() === '') {
      setKey('');
      return;
    }
    suggestWorkspaceKey(value.trim())
      .then((suggested) => setKey((current) => (keyEdited.current ? current : suggested)))
      .catch(() => undefined);
  }, SEARCH_DEBOUNCE_MS);

  const create = useMutation({
    mutationFn: () => createWorkspace(name.trim(), key),
    onSuccess: async (project) => {
      await queryClient.invalidateQueries({ queryKey: ['scopes'] });
      onDone?.();
      const href = scopeHref({ levelKey: PROJECT_LEVEL, key: project.key }, [organization.scope, ...organization.chain], 'issues');
      if (href) {
        await router.navigate({ href });
      }
    },
  });

  const problem = keyProblem(key);
  return (
    <Stack
      component="form"
      spacing={1}
      aria-label="New project"
      onSubmit={(event) => {
        event.preventDefault();
        create.mutate();
      }}
    >
      <Stack direction="row" spacing={1} sx={{ alignItems: 'flex-start' }}>
        <TextField
          size="small"
          label="Project name"
          value={name}
          autoFocus
          onChange={(event) => {
            setName(event.target.value);
            if (!keyEdited.current) {
              suggest.call(event.target.value);
            }
          }}
          slotProps={{ htmlInput: { maxLength: NAME_MAX } }}
          sx={{ flex: 2 }}
        />
        <TextField
          size="small"
          label="Key"
          value={key}
          onChange={(event) => {
            keyEdited.current = true;
            setKey(event.target.value.toUpperCase());
          }}
          error={name.trim() !== '' && problem !== null}
          helperText={problem && name.trim() !== '' ? problem : `In addresses: …/projects/${key || 'KEY'}. It cannot change later.`}
          slotProps={{ htmlInput: { maxLength: 10 } }}
          sx={{ flex: 1 }}
        />
        <Button type="submit" variant="contained" disabled={name.trim() === '' || problem !== null} loading={create.isPending}>
          Create
        </Button>
      </Stack>
      {create.isError && <ErrorPanel error={create.error} title="Could not create the project" />}
    </Stack>
  );
}
