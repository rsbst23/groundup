import Alert from '@mui/material/Alert';
import Button from '@mui/material/Button';
import Chip from '@mui/material/Chip';
import Paper from '@mui/material/Paper';
import Stack from '@mui/material/Stack';
import Table from '@mui/material/Table';
import TableBody from '@mui/material/TableBody';
import TableCell from '@mui/material/TableCell';
import TableHead from '@mui/material/TableHead';
import TableRow from '@mui/material/TableRow';
import Tooltip from '@mui/material/Tooltip';
import Typography from '@mui/material/Typography';
import { useQuery } from '@tanstack/react-query';
import { useState } from 'react';
import { getClientKeys } from '../../api/clientKeys';
import { clientKeyOriginLabel, clientKeyPurposeLabel, clientKeyStatusLabel } from '../../api/labels';
import { ErrorPanel } from '../../components/ErrorPanel';
import { formatDateTime } from '../common/dates';
import { CLIENT_KEYS_QUERY_KEY, clientCheck, inUseFirst, keyNote, keysNeedingReplacement, REPAIR, statusColor } from './clientKeys';
import { ImportClientKeyDialog } from './ImportClientKeyDialog';
import { RepairClientKeysDialog } from './RepairClientKeysDialog';
import { RotateClientKeysDialog } from './RotateClientKeysDialog';


/** Why Rotate now and Import are unavailable while a key is still being published. */
const IN_PROGRESS = 'A new key is still being published to every client. Try again once it is Active.';

/**
 * System › Sign-in keys (GU-143): the keys the API proves its identity to Keycloak with (no client secret anywhere).
 * Every key with its status and what it needs, the last check of the clients, Rotate now (with the immediate removal
 * of the old key behind a confirmation), Import a key, and Repair with Keycloak admin (the way back when the clients
 * and the keys are out of step, and how the provisioning client gets a new key). System Admins only.
 */
export function ClientKeysPage() {
  const overview = useQuery({ queryKey: CLIENT_KEYS_QUERY_KEY, queryFn: ({ signal }) => getClientKeys(signal) });
  const [rotating, setRotating] = useState(false);
  const [importing, setImporting] = useState(false);
  const [repairing, setRepairing] = useState(false);
  const [done, setDone] = useState<string | null>(null);

  const data = overview.data;
  const check = data ? clientCheck(data, formatDateTime) : null;
  const due = data ? keysNeedingReplacement(data) : [];
  const busy = data?.rotationInProgress ?? false;
  const action = (label: string, onClick: () => void) => {
    const button = (
      <Button variant={label === 'Rotate now' ? 'contained' : 'outlined'} disabled={!data || busy} onClick={onClick}>
        {label}
      </Button>
    );
    return busy ? (
      <Tooltip title={IN_PROGRESS}>
        <span>{button}</span>
      </Tooltip>
    ) : (
      button
    );
  };

  return (
    <Paper sx={{ p: 3 }}>
      <Typography variant="h5" gutterBottom>
        Sign-in keys
      </Typography>
      <Typography color="text.secondary" gutterBottom>
        The API proves to Keycloak that it is the API by signing with a private key; Keycloak holds only the public key.
        There is no client secret. The key is replaced automatically on its date, published to every client before it is
        used, so no sign-in fails. Rotate now replaces it at once; Import a key uses one your deployment supplies. If the
        clients and the keys get out of step, or the provisioning client needs a new key, use Repair with Keycloak admin.
      </Typography>

      <Stack direction="row" spacing={1} sx={{ my: 2 }}>
        {action('Rotate now', () => {
          setDone(null);
          setRotating(true);
        })}
        {action('Import a key', () => {
          setDone(null);
          setImporting(true);
        })}
        <Button
          disabled={!data}
          onClick={() => {
            setDone(null);
            setRepairing(true);
          }}
        >
          {REPAIR}
        </Button>
      </Stack>

      {done && (
        <Alert severity="success" sx={{ mb: 2 }} onClose={() => setDone(null)}>
          {done}
        </Alert>
      )}
      {overview.isError && <ErrorPanel error={overview.error} title="Could not load the sign-in keys" />}
      {busy && (
        <Alert severity="info" sx={{ mb: 2 }}>
          {IN_PROGRESS} The background run finishes it if a client could not be reached.
        </Alert>
      )}
      {due.map((key) => (
        <Alert key={key.kid} severity="warning" sx={{ mb: 2 }}>
          {clientKeyPurposeLabel(key.purpose)} key {key.kid}: {keyNote(key)}
        </Alert>
      ))}
      {check && (
        <Alert severity={check.warning ? 'warning' : 'info'} variant="outlined" sx={{ mb: 2 }}>
          {check.text}
        </Alert>
      )}

      {data && (
        <Table size="small" aria-label="Sign-in keys">
          <TableHead>
            <TableRow>
              <TableCell>Key</TableCell>
              <TableCell>For</TableCell>
              <TableCell>Algorithm</TableCell>
              <TableCell>Status</TableCell>
              <TableCell>Origin</TableCell>
              <TableCell>Since</TableCell>
              <TableCell>Notes</TableCell>
            </TableRow>
          </TableHead>
          <TableBody>
            {data.keys.length === 0 && (
              <TableRow>
                <TableCell colSpan={7}>
                  <Typography variant="body2" color="text.secondary">
                    No keys yet: the setup step keycloak-bootstrap creates the first ones.
                  </Typography>
                </TableCell>
              </TableRow>
            )}
            {inUseFirst(data.keys).map((key) => (
              <TableRow key={key.kid} data-kid={key.kid}>
                <TableCell sx={{ fontFamily: 'fontFamilyMono' }}>{key.kid}</TableCell>
                <TableCell>{clientKeyPurposeLabel(key.purpose)}</TableCell>
                <TableCell>{key.algorithm}</TableCell>
                <TableCell>
                  <Chip size="small" label={clientKeyStatusLabel(key.status)} color={statusColor(key.status)} />
                </TableCell>
                <TableCell>{clientKeyOriginLabel(key.origin)}</TableCell>
                <TableCell>{formatDateTime(key.retiredAt ?? key.retiringAt ?? key.activatedAt ?? key.createdAt)}</TableCell>
                <TableCell>
                  <Typography variant="body2" color={key.needsReplacement ? 'warning.main' : 'text.secondary'}>
                    {keyNote(key)}
                  </Typography>
                </TableCell>
              </TableRow>
            ))}
          </TableBody>
        </Table>
      )}

      {rotating && <RotateClientKeysDialog onClose={() => setRotating(false)} onDone={setDone} />}
      {repairing && <RepairClientKeysDialog onClose={() => setRepairing(false)} onDone={setDone} />}
      {importing && data && <ImportClientKeyDialog warningDays={data.warningDays} onClose={() => setImporting(false)} onDone={setDone} />}
    </Paper>
  );
}
