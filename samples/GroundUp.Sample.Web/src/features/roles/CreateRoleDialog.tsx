import Button from '@mui/material/Button';
import Dialog from '@mui/material/Dialog';
import DialogActions from '@mui/material/DialogActions';
import DialogContent from '@mui/material/DialogContent';
import DialogTitle from '@mui/material/DialogTitle';
import FormControl from '@mui/material/FormControl';
import FormControlLabel from '@mui/material/FormControlLabel';
import FormLabel from '@mui/material/FormLabel';
import Radio from '@mui/material/Radio';
import RadioGroup from '@mui/material/RadioGroup';
import Stack from '@mui/material/Stack';
import TextField from '@mui/material/TextField';
import { useState } from 'react';
import type { CreateRoleRequest } from '../../api/types';
import { ErrorPanel } from '../../components/ErrorPanel';
import type { RoleTargetChoice } from './roleScope';
import { ROLE_DESCRIPTION_MAX, ROLE_NAME_MAX } from './roleText';

interface CreateRoleDialogProps {
  open: boolean;
  /** The answers to "Who is this role for?"; the first is the current scope. The question shows only when there are more. */
  choices: RoleTargetChoice[];
  busy: boolean;
  error: unknown;
  onSubmit: (request: CreateRoleRequest) => void;
  onClose: () => void;
}

/**
 * Name, description and who the role is for (GU-105: people in this scope, or in each scope of a level
 * below it). A new role grants nothing until a policy is attached.
 */
export function CreateRoleDialog({ open, choices, busy, error, onSubmit, onClose }: CreateRoleDialogProps) {
  const [name, setName] = useState('');
  const [description, setDescription] = useState('');
  const [target, setTarget] = useState<string | null>(null);
  const levelKey = target ?? choices[0]?.levelKey ?? null;
  const ready = name.trim() !== '' && name.trim().length <= ROLE_NAME_MAX && description.length <= ROLE_DESCRIPTION_MAX;

  return (
    <Dialog open={open} onClose={busy ? undefined : onClose} fullWidth maxWidth="sm">
      <DialogTitle>New role</DialogTitle>
      <DialogContent>
        <Stack spacing={2} sx={{ mt: 1 }}>
          <TextField
            label="Name"
            size="small"
            required
            autoFocus
            value={name}
            onChange={(event) => setName(event.target.value)}
            slotProps={{ htmlInput: { maxLength: ROLE_NAME_MAX } }}
            helperText="Unique among the roles defined here, ignoring case."
          />
          <TextField
            label="Description (optional)"
            size="small"
            multiline
            minRows={2}
            value={description}
            onChange={(event) => setDescription(event.target.value)}
            slotProps={{ htmlInput: { maxLength: ROLE_DESCRIPTION_MAX } }}
          />
          {choices.length > 1 && (
            <FormControl>
              <FormLabel id="role-target">Who is this role for?</FormLabel>
              <RadioGroup aria-labelledby="role-target" value={levelKey ?? ''} onChange={(event) => setTarget(event.target.value)}>
                {choices.map((choice) => (
                  <FormControlLabel key={choice.levelKey} value={choice.levelKey} control={<Radio size="small" />} label={choice.label} />
                ))}
              </RadioGroup>
            </FormControl>
          )}
          {Boolean(error) && <ErrorPanel error={error} title="Could not create the role" />}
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
          onClick={() => onSubmit({ name: name.trim(), description: description.trim() || null, assignableLevelKey: levelKey })}
        >
          Create
        </Button>
      </DialogActions>
    </Dialog>
  );
}
