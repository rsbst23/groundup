import Button from '@mui/material/Button';
import Dialog from '@mui/material/Dialog';
import DialogActions from '@mui/material/DialogActions';
import DialogContent from '@mui/material/DialogContent';
import DialogTitle from '@mui/material/DialogTitle';
import MenuItem from '@mui/material/MenuItem';
import Stack from '@mui/material/Stack';
import TextField from '@mui/material/TextField';
import { useMutation, useQueryClient } from '@tanstack/react-query';
import { useState } from 'react';
import { AREA_NAME_MAX, createArea, updateArea, type AreaDto } from '../../api/areas';
import { fieldErrorsFor } from '../../api/errors';
import { ErrorPanel } from '../../components/ErrorPanel';
import { issuesKey } from '../issues/issuesQuery';
import { areaRows, moveTargets } from './areaTree';
import { accessGrantsKey, areasKey } from './areasQuery';

const FIELDS = ['name', 'parentId'] as const;

/** The value of "Top of the project" in the parent select. */
const TOP = 'top';

interface AreaDialogProps {
  projectId: string;
  areas: readonly AreaDto[];
  /** The area to rename or move; none to create one. */
  area?: AreaDto;
  /** Where a new area goes; null for the top. */
  parentId?: string | null;
  onClose: () => void;
  onSaved: (area: AreaDto) => void;
}

/**
 * Creates an area, or renames and moves one (GU-40). Moving takes everything inside it along, and its issues follow
 * the grants of the new place at once; an area cannot move inside itself. A name is used once among siblings.
 */
export function AreaDialog({ projectId, areas, area, parentId: preset = null, onClose, onSaved }: AreaDialogProps) {
  const queryClient = useQueryClient();
  const [name, setName] = useState(area?.name ?? '');
  const [parentId, setParentId] = useState<string | null>(area ? area.parentId : preset);
  const targets = area ? moveTargets(areas, area.id) : areaRows(areas);
  const save = useMutation({
    mutationFn: () => {
      const changes = { name: name.trim(), parentId, ...(area && area.parentId === parentId ? { order: area.order } : {}) };
      return area ? updateArea(projectId, area.id, changes) : createArea(projectId, changes);
    },
    onSuccess: async (saved) => {
      await queryClient.invalidateQueries({ queryKey: areasKey });
      // A move changes the inherited grants; a rename the names in the issue lists
      await queryClient.invalidateQueries({ queryKey: accessGrantsKey });
      await queryClient.invalidateQueries({ queryKey: issuesKey });
      onSaved(saved);
    },
  });
  const { byField } = fieldErrorsFor(save.error, FIELDS);
  const unchanged = area !== undefined && name.trim() === area.name && parentId === area.parentId;
  const ready = name.trim() !== '' && !unchanged;
  const title = area ? `Change ${area.name}` : 'Add area';
  return (
    <Dialog open onClose={save.isPending ? undefined : onClose} fullWidth maxWidth="xs" aria-labelledby="area-dialog-title">
      <form
        onSubmit={(event) => {
          event.preventDefault();
          if (ready) {
            save.mutate();
          }
        }}
      >
        <DialogTitle id="area-dialog-title">{title}</DialogTitle>
        <DialogContent>
          <Stack spacing={2} sx={{ mt: 1 }}>
            <TextField
              label="Name"
              size="small"
              autoFocus
              value={name}
              onChange={(event) => {
                save.reset();
                setName(event.target.value);
              }}
              error={Boolean(byField.name)}
              helperText={byField.name ?? 'Used once among the areas beside it.'}
              slotProps={{ htmlInput: { maxLength: AREA_NAME_MAX } }}
            />
            <TextField
              select
              label="Inside"
              size="small"
              value={parentId ?? TOP}
              onChange={(event) => {
                save.reset();
                setParentId(event.target.value === TOP ? null : event.target.value);
              }}
              error={Boolean(byField.parentId)}
              helperText={byField.parentId ?? (area ? 'Everything inside it moves along.' : undefined)}
            >
              <MenuItem value={TOP}>Top of the project</MenuItem>
              {targets.map((row) => (
                <MenuItem key={row.area.id} value={row.area.id} sx={{ pl: 2 + row.depth * 2 }}>
                  {row.area.name}
                </MenuItem>
              ))}
            </TextField>
            {save.isError && <ErrorPanel error={save.error} title={area ? `Could not change ${area.name}` : 'Could not add the area'} placedFields={FIELDS} />}
          </Stack>
        </DialogContent>
        <DialogActions>
          <Button onClick={onClose} disabled={save.isPending}>
            Cancel
          </Button>
          <Button type="submit" variant="contained" disabled={!ready} loading={save.isPending}>
            {area ? 'Save' : 'Add'}
          </Button>
        </DialogActions>
      </form>
    </Dialog>
  );
}
