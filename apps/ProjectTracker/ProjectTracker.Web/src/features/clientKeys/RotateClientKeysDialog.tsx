import Alert from '@mui/material/Alert';
import Checkbox from '@mui/material/Checkbox';
import FormControlLabel from '@mui/material/FormControlLabel';
import Stack from '@mui/material/Stack';
import { useMutation, useQueryClient } from '@tanstack/react-query';
import { useState } from 'react';
import { rotateClientKeys } from '../../api/clientKeys';
import { ClientKeyPurpose, ClientKeyStatus } from '../../api/labels';
import { ErrorPanel } from '../../components/ErrorPanel';
import { ConfirmDialog } from '../common/ConfirmDialog';
import { CLIENT_KEYS_QUERY_KEY } from './clientKeys';

interface RotateClientKeysDialogProps {
  onClose: () => void;
  /** Called with what happened, once the rotation ran. */
  onDone: (message: string) => void;
}

/**
 * Rotate now (GU-143 design §6.6). By default the old key stays published for the grace period, so sign-ins in flight
 * on every instance finish. "Remove the old key at once" is for a key that was exposed: it is removed from every
 * client in the same step, and the confirm button turns red to say that something is taken away.
 */
export function RotateClientKeysDialog({ onClose, onDone }: RotateClientKeysDialogProps) {
  const queryClient = useQueryClient();
  const [immediately, setImmediately] = useState(false);
  const rotate = useMutation({
    mutationFn: () => rotateClientKeys(immediately),
    onSuccess: async (overview) => {
      queryClient.setQueryData(CLIENT_KEYS_QUERY_KEY, overview);
      const active = overview.keys.find((k) => k.purpose === ClientKeyPurpose.KeycloakClients && k.status === ClientKeyStatus.Active);
      onDone(
        overview.rotationInProgress
          ? 'The new key is being published; it becomes Active once every client has it.'
          : `Key ${active?.kid ?? ''} is Active${immediately ? ' and the old key was removed from every client' : ''}.`,
      );
      onClose();
    },
  });

  return (
    <ConfirmDialog
      open
      title="Rotate the sign-in key now?"
      confirmLabel={immediately ? 'Rotate and remove the old key' : 'Rotate now'}
      destructive={immediately}
      busy={rotate.isPending}
      onConfirm={() => rotate.mutate()}
      onClose={onClose}
    >
      <Stack spacing={2}>
        <span>
          A new key is created, published to every Keycloak client, then used for every sign-in. The old key stays
          published for a few minutes so sign-ins already in progress finish, then it is removed.
        </span>
        <FormControlLabel
          control={<Checkbox checked={immediately} disabled={rotate.isPending} onChange={(event) => setImmediately(event.target.checked)} />}
          label="Remove the old key at once (the key was exposed)"
        />
        {immediately && (
          <Alert severity="warning">
            The old key stops working everywhere straight away. A sign-in in progress on another instance of the API may
            fail once; the person signs in again.
          </Alert>
        )}
        {rotate.isError && <ErrorPanel error={rotate.error} title="Could not rotate the key" />}
      </Stack>
    </ConfirmDialog>
  );
}
