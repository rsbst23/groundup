import Alert from '@mui/material/Alert';
import Button from '@mui/material/Button';
import Dialog from '@mui/material/Dialog';
import DialogActions from '@mui/material/DialogActions';
import DialogContent from '@mui/material/DialogContent';
import DialogTitle from '@mui/material/DialogTitle';
import Stack from '@mui/material/Stack';
import TextField from '@mui/material/TextField';
import { useMutation, useQueryClient } from '@tanstack/react-query';
import { useState } from 'react';
import { importClientKey } from '../../api/clientKeys';
import { ErrorPanel } from '../../components/ErrorPanel';
import { CLIENT_KEYS_QUERY_KEY, looksLikePem, newTestKeyPem } from './clientKeys';
import { fontFamilyMono } from '../../theme/tokens';

interface ImportClientKeyDialogProps {
  /** How many days before its date GroundUp starts warning about an imported key. */
  warningDays: number;
  onClose: () => void;
  /** Called with what happened, once the key was imported. */
  onDone: (message: string) => void;
}

/**
 * Import a key (GU-143 design §7, Requirement 9.4): a private key the deployment supplies, pasted as PEM. It replaces
 * the current key the way Rotate now does. The warning says what changes: an imported key is not rotated
 * automatically. The text is cleared on success and never kept anywhere in the page.
 */
export function ImportClientKeyDialog({ warningDays, onClose, onDone }: ImportClientKeyDialogProps) {
  const queryClient = useQueryClient();
  const [pem, setPem] = useState('');
  const upload = useMutation({
    mutationFn: () => importClientKey(pem.trim()),
    onSuccess: (overview) => {
      setPem('');
      queryClient.setQueryData(CLIENT_KEYS_QUERY_KEY, overview);
      onDone(
        overview.rotationInProgress
          ? 'The imported key is being published; it becomes Active once every client has it.'
          : 'The imported key is Active.',
      );
      onClose();
    },
  });

  return (
    <Dialog open onClose={upload.isPending ? undefined : onClose} fullWidth maxWidth="sm" aria-labelledby="import-key-title">
      <form
        onSubmit={(event) => {
          event.preventDefault();
          if (looksLikePem(pem)) {
            upload.mutate();
          }
        }}
      >
        <DialogTitle id="import-key-title">Import a sign-in key</DialogTitle>
        <DialogContent>
          <Stack spacing={2} sx={{ mt: 1 }}>
            <Alert severity="warning">
              An imported key is not rotated automatically. From {warningDays} days before its date GroundUp warns here and
              in the health check; replace it by importing the next key, or with Rotate now (which goes back to a
              generated key).
            </Alert>
            <TextField
              label="Private key (PEM)"
              placeholder={'-----BEGIN PRIVATE KEY-----\n…\n-----END PRIVATE KEY-----'}
              multiline
              minRows={8}
              autoFocus
              value={pem}
              onChange={(event) => {
                upload.reset();
                setPem(event.target.value);
              }}
              helperText="PKCS#8, unencrypted: a P-256 key (ES256) or an RSA key of at least 3072 bits (PS256). It is stored encrypted and never shown again."
              slotProps={{ htmlInput: { spellCheck: false, autoComplete: 'off', style: { fontFamily: fontFamilyMono } } }}
            />
            {import.meta.env.DEV && (
              <Button
                size="small"
                sx={{ alignSelf: 'flex-start' }}
                disabled={upload.isPending}
                onClick={() => {
                  upload.reset();
                  void newTestKeyPem().then(setPem);
                }}
              >
                Fill with a new test key (development only)
              </Button>
            )}
            {upload.isError && <ErrorPanel error={upload.error} title="Could not import the key" />}
          </Stack>
        </DialogContent>
        <DialogActions>
          <Button onClick={onClose} disabled={upload.isPending}>
            Cancel
          </Button>
          <Button type="submit" variant="contained" disabled={!looksLikePem(pem)} loading={upload.isPending}>
            Import
          </Button>
        </DialogActions>
      </form>
    </Dialog>
  );
}
