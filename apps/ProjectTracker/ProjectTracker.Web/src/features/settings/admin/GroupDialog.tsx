import Button from '@mui/material/Button';
import Dialog from '@mui/material/Dialog';
import DialogActions from '@mui/material/DialogActions';
import DialogContent from '@mui/material/DialogContent';
import DialogTitle from '@mui/material/DialogTitle';
import Stack from '@mui/material/Stack';
import TextField from '@mui/material/TextField';
import { useState } from 'react';
import type { SettingGroupDto, SettingGroupRequest } from '../../../api/types';
import { ErrorPanel } from '../../../components/ErrorPanel';

const KEY_PATTERN = /^[A-Za-z0-9][A-Za-z0-9._-]{0,99}$/;

interface GroupDialogProps {
  /** The group to edit; undefined for a new one. */
  group?: SettingGroupDto;
  busy: boolean;
  error: unknown;
  onSubmit: (request: SettingGroupRequest) => void;
  onClose: () => void;
}

/** A settings group, new or edited (GU-91). Mount it per group (a `key`): the form starts from the group. */
export function GroupDialog({ group, busy, error, onSubmit, onClose }: GroupDialogProps) {
  const [key, setKey] = useState(group?.key ?? '');
  const [name, setName] = useState(group?.displayName ?? '');
  const [description, setDescription] = useState(group?.description ?? '');
  const [icon, setIcon] = useState(group?.icon ?? '');
  const [order, setOrder] = useState(String(group?.displayOrder ?? 0));
  const keyProblem = KEY_PATTERN.test(key.trim()) ? undefined : 'Letters, digits, dots, dashes and underscores.';
  const orderProblem = /^-?\d+$/.test(order.trim()) ? undefined : 'A whole number.';
  const ready = !keyProblem && !orderProblem && name.trim() !== '';
  return (
    <Dialog open onClose={busy ? undefined : onClose} fullWidth maxWidth="sm">
      <DialogTitle>{group ? `Edit ${group.displayName}` : 'New group'}</DialogTitle>
      <DialogContent>
        <Stack spacing={2} sx={{ mt: 1 }}>
          <TextField size="small" label="Key" required value={key} onChange={(event) => setKey(event.target.value)} error={key !== '' && keyProblem !== undefined} helperText={keyProblem && key !== '' ? keyProblem : 'The settings list filters by it.'} />
          <TextField size="small" label="Name" required value={name} onChange={(event) => setName(event.target.value)} />
          <TextField size="small" label="Description" multiline minRows={2} value={description} onChange={(event) => setDescription(event.target.value)} />
          <Stack direction="row" spacing={2}>
            <TextField size="small" label="Icon" value={icon} onChange={(event) => setIcon(event.target.value)} helperText="A name the app maps to an icon." fullWidth />
            <TextField size="small" label="Order" value={order} onChange={(event) => setOrder(event.target.value)} error={orderProblem !== undefined} helperText={orderProblem ?? 'Lower comes first.'} fullWidth />
          </Stack>
          {Boolean(error) && <ErrorPanel error={error} title="Could not save the group" />}
        </Stack>
      </DialogContent>
      <DialogActions>
        <Button onClick={onClose} disabled={busy}>
          Cancel
        </Button>
        <Button
          variant="contained"
          loading={busy}
          disabled={!ready}
          onClick={() =>
            onSubmit({
              key: key.trim(),
              displayName: name.trim(),
              description: description.trim() || null,
              icon: icon.trim() || null,
              displayOrder: Number(order.trim()),
            })
          }
        >
          {group ? 'Save' : 'Create'}
        </Button>
      </DialogActions>
    </Dialog>
  );
}
