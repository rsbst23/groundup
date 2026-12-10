import Button from '@mui/material/Button';
import Stack from '@mui/material/Stack';
import TextField from '@mui/material/TextField';
import { useMutation, useQueryClient } from '@tanstack/react-query';
import { useState } from 'react';
import { createWorkspace, WORKSPACE_LEVEL } from '../api/workspaces';
import { useSessionActions } from '../features/session/useSessionActions';
import { ErrorPanel } from './ErrorPanel';

/** The workspace name's limit (the sample's validator). */
const NAME_MAX = 200;

interface NewWorkspaceFormProps {
  /** The organization the workspace goes into: the session's tenant. */
  organizationName: string;
  onDone: () => void;
}

/**
 * Creates a workspace in the session's organization and enters it (GU-105 task 13, for testing the
 * scoped pages; the sample has no workspace page yet). The creator becomes its Workspace Admin.
 */
export function NewWorkspaceForm({ organizationName, onDone }: NewWorkspaceFormProps) {
  const queryClient = useQueryClient();
  const { switchScope } = useSessionActions();
  const [name, setName] = useState('');
  const create = useMutation({
    mutationFn: createWorkspace,
    onSuccess: async (workspace) => {
      await queryClient.invalidateQueries({ queryKey: ['scopes'] });
      switchScope.mutate({ levelKey: WORKSPACE_LEVEL, scopeId: workspace.id }, { onSuccess: onDone });
    },
  });
  const trimmed = name.trim();
  return (
    <Stack
      component="form"
      spacing={1}
      sx={{ mt: 2 }}
      onSubmit={(event) => {
        event.preventDefault();
        create.mutate(trimmed);
      }}
    >
      <Stack direction="row" spacing={1} sx={{ alignItems: 'flex-start' }}>
        <TextField
          size="small"
          fullWidth
          autoFocus
          label={`New workspace in ${organizationName}`}
          value={name}
          onChange={(event) => setName(event.target.value)}
          slotProps={{ htmlInput: { maxLength: NAME_MAX } }}
          helperText="You become its Workspace Admin, and the app takes you there."
        />
        <Button
          type="submit"
          variant="contained"
          disabled={trimmed === ''}
          loading={create.isPending || switchScope.isPending}
        >
          Create
        </Button>
      </Stack>
      {create.isError && <ErrorPanel error={create.error} title="Could not create the workspace" />}
      {switchScope.isError && <ErrorPanel error={switchScope.error} title="Created, but could not go there" />}
    </Stack>
  );
}
