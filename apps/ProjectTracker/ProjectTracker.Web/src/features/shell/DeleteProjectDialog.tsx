import Alert from '@mui/material/Alert';
import Button from '@mui/material/Button';
import Dialog from '@mui/material/Dialog';
import DialogActions from '@mui/material/DialogActions';
import DialogContent from '@mui/material/DialogContent';
import DialogContentText from '@mui/material/DialogContentText';
import DialogTitle from '@mui/material/DialogTitle';
import TextField from '@mui/material/TextField';
import { useMutation, useQueryClient } from '@tanstack/react-query';
import { useRouter } from '@tanstack/react-router';
import { useState } from 'react';
import { deleteProject } from '../../api/projects';
import type { ResolvedScopeDto } from '../../api/types';
import { ErrorPanel } from '../../components/ErrorPanel';
import { scopeHref } from '../../routing/addresses';
import { resetResolvedAddresses } from '../scopes/resolveAddress';
import { useSession } from '../session/sessionQuery';
import { projectsKey } from './projectsQuery';
import { starsKey } from '../stars/starsQuery';
import { forgetRecentProject } from '../recent/recentStore';

interface DeleteProjectDialogProps {
  project: { id: string; name: string; key: string };
  organization: ResolvedScopeDto;
  onClose: () => void;
}

/**
 * Deleting a project (GU-113), as Jira asks: the project's key is typed to confirm. Its members and roles,
 * its implicit role, its keys and its setting values go with it. Afterwards the person lands on the
 * organization's Projects page. Mounted only while open.
 */
export function DeleteProjectDialog({ project, organization, onClose }: DeleteProjectDialogProps) {
  const router = useRouter();
  const queryClient = useQueryClient();
  const { me } = useSession();
  const [typed, setTyped] = useState('');
  const confirmed = typed.trim().toUpperCase() === project.key.toUpperCase();
  const remove = useMutation({
    mutationFn: () => deleteProject(project.id),
    onSuccess: async () => {
      if (me?.userId) {
        forgetRecentProject(me.userId, organization.scope.scopeId, project.id);
      }
      // The key no longer names this project: a project created with it later must not be taken for it
      resetResolvedAddresses(queryClient);
      // Leave the project first: its pages and its scope no longer exist
      const href = scopeHref(organization.scope, organization.chain, 'projects');
      if (href) {
        await router.navigate({ href });
      }
      await queryClient.invalidateQueries({ queryKey: projectsKey });
      await queryClient.invalidateQueries({ queryKey: ['scopes'] });
      // GU-122: its stars went with it
      await queryClient.invalidateQueries({ queryKey: starsKey });
      onClose();
    },
  });
  return (
    <Dialog open onClose={remove.isPending ? undefined : onClose} fullWidth maxWidth="sm" aria-labelledby="delete-project-title">
      <form
        onSubmit={(event) => {
          event.preventDefault();
          if (confirmed) {
            remove.mutate();
          }
        }}
      >
        <DialogTitle id="delete-project-title">Delete project</DialogTitle>
        <DialogContent>
          <Alert severity="warning" sx={{ mb: 2 }}>
            This deletes <strong>{project.name}</strong> for good: its members and their roles, its roles and policies, its access level and its settings go with it. Its key stays free.
          </Alert>
          <DialogContentText sx={{ mb: 1 }}>
            Type the project&apos;s key, <strong>{project.key}</strong>, to confirm.
          </DialogContentText>
          <TextField
            label="Project key"
            size="small"
            fullWidth
            autoFocus
            value={typed}
            onChange={(event) => setTyped(event.target.value)}
            slotProps={{ htmlInput: { maxLength: 10 } }}
          />
          {remove.isError && <ErrorPanel error={remove.error} title="Could not delete the project" />}
        </DialogContent>
        <DialogActions>
          <Button onClick={onClose} disabled={remove.isPending}>
            Cancel
          </Button>
          <Button type="submit" color="error" variant="contained" disabled={!confirmed} loading={remove.isPending}>
            Delete project
          </Button>
        </DialogActions>
      </form>
    </Dialog>
  );
}
