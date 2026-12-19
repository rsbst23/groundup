import Alert from '@mui/material/Alert';
import Button from '@mui/material/Button';
import Checkbox from '@mui/material/Checkbox';
import Dialog from '@mui/material/Dialog';
import DialogActions from '@mui/material/DialogActions';
import DialogContent from '@mui/material/DialogContent';
import DialogTitle from '@mui/material/DialogTitle';
import FormControlLabel from '@mui/material/FormControlLabel';
import Stack from '@mui/material/Stack';
import TextField from '@mui/material/TextField';
import Typography from '@mui/material/Typography';
import { useMutation, useQueryClient } from '@tanstack/react-query';
import { useState } from 'react';
import { repairClientKeys } from '../../api/clientKeys';
import { ErrorPanel } from '../../components/ErrorPanel';
import { CLIENT_KEYS_QUERY_KEY, REPAIR } from './clientKeys';

interface RepairClientKeysDialogProps {
  onClose: () => void;
  /** Called with what happened, once the clients were repaired. */
  onDone: (message: string) => void;
}

/**
 * Repair with Keycloak admin (GU-143): what the setup step keycloak-bootstrap does, after setup. Signed in once to
 * Keycloak's master realm, the API puts its keys back on every client: after a database restore, a client changed by
 * hand, or a changed master key, when it cannot sign in to fix them itself. It is also how the provisioning client gets
 * a new key. The username and password go with this one request and are never stored; the password is cleared once
 * the request is answered.
 */
export function RepairClientKeysDialog({ onClose, onDone }: RepairClientKeysDialogProps) {
  const queryClient = useQueryClient();
  const [username, setUsername] = useState('');
  const [password, setPassword] = useState('');
  const [replace, setReplace] = useState(false);
  const [immediately, setImmediately] = useState(false);
  const repair = useMutation({
    mutationFn: () =>
      repairClientKeys({ masterAdminUsername: username.trim(), masterAdminPassword: password, replaceProvisioningKey: replace, immediately: replace && immediately }),
    onSettled: () => setPassword(''),
    onSuccess: (overview) => {
      queryClient.setQueryData(CLIENT_KEYS_QUERY_KEY, overview);
      onDone(
        replace
          ? `The Keycloak clients carry the current keys again, and the provisioning client has a new key${immediately ? ' (the old one was removed)' : ''}.`
          : 'The Keycloak clients carry the current keys again.',
      );
      onClose();
    },
  });
  const ready = username.trim() !== '' && password !== '';

  return (
    <Dialog open onClose={repair.isPending ? undefined : onClose} fullWidth maxWidth="sm" aria-labelledby="repair-keys-title">
      <form
        autoComplete="off"
        onSubmit={(event) => {
          event.preventDefault();
          if (ready) {
            repair.mutate();
          }
        }}
      >
        <DialogTitle id="repair-keys-title">{REPAIR}</DialogTitle>
        <DialogContent>
          <Stack spacing={2} sx={{ mt: 1 }}>
            <Typography variant="body2" color="text.secondary">
              Puts the API's keys back on every Keycloak client, as setup did. Use it when the clients are out of step (after
              restoring a backup, or a client changed by hand), when the master key changed, or to give the provisioning
              client a new key. It needs a Keycloak master-realm administrator; the sign-in is used for this request only and
              never stored.
            </Typography>
            <TextField
              label="Keycloak admin username"
              size="small"
              autoFocus
              value={username}
              onChange={(event) => {
                repair.reset();
                setUsername(event.target.value);
              }}
              slotProps={{ htmlInput: { autoComplete: 'off', spellCheck: false } }}
            />
            <TextField
              label="Keycloak admin password"
              size="small"
              type="password"
              value={password}
              onChange={(event) => {
                repair.reset();
                setPassword(event.target.value);
              }}
              slotProps={{ htmlInput: { autoComplete: 'new-password' } }}
            />
            <FormControlLabel
              control={
                <Checkbox
                  checked={replace}
                  disabled={repair.isPending}
                  onChange={(event) => {
                    setReplace(event.target.checked);
                    if (!event.target.checked) {
                      setImmediately(false);
                    }
                  }}
                />
              }
              label="Give the provisioning client a new key"
            />
            <FormControlLabel
              sx={{ pl: 4 }}
              control={<Checkbox checked={immediately} disabled={!replace || repair.isPending} onChange={(event) => setImmediately(event.target.checked)} />}
              label="Remove its old key at once (the key was exposed)"
            />
            {replace && !immediately && (
              <Alert severity="info">The old provisioning key stays on its client until the next repair, so nothing in progress fails.</Alert>
            )}
            {immediately && (
              <Alert severity="warning">The old provisioning key stops working now; an enterprise organization being created at this moment may fail once.</Alert>
            )}
            {repair.isError && <ErrorPanel error={repair.error} title="Could not repair the Keycloak clients" />}
          </Stack>
        </DialogContent>
        <DialogActions>
          <Button onClick={onClose} disabled={repair.isPending}>
            Cancel
          </Button>
          <Button type="submit" variant="contained" disabled={!ready} loading={repair.isPending}>
            Repair
          </Button>
        </DialogActions>
      </form>
    </Dialog>
  );
}
