import MenuItem from '@mui/material/MenuItem';
import TextField from '@mui/material/TextField';
import { useQuery } from '@tanstack/react-query';
import { pickableAreas } from './areaTree';
import { areasQueryOptions } from './areasQuery';

interface AreaPickerProps {
  projectId: string;
  /** The area's id, or null for none. */
  value: string | null;
  onChange: (areaId: string | null) => void;
  disabled?: boolean;
  /** The API's field error for `areaId`. */
  error?: string;
}

/** The value of "No area" in the select (an empty value would show as no choice). */
const NO_AREA = 'none';

/**
 * The issue's area (GU-40): No area, or one of the project's areas where the person may create issues, shown as a tree.
 * The issue's own area stays offered when they may not. Who sees the issue follows the area's grants; the API decides.
 */
export function AreaPicker({ projectId, value, onChange, disabled, error }: AreaPickerProps) {
  const areas = useQuery(areasQueryOptions(projectId));
  const rows = pickableAreas(areas.data ?? [], value);
  // Until the areas arrive, the chosen one is not among the options: show it as none rather than warn
  const shown = value && rows.some((row) => row.area.id === value) ? value : NO_AREA;
  if (areas.isSuccess && areas.data.length === 0) {
    return null;
  }
  return (
    <TextField
      select
      size="small"
      label="Area"
      value={shown}
      disabled={disabled || !areas.isSuccess}
      onChange={(event) => onChange(event.target.value === NO_AREA ? null : event.target.value)}
      error={Boolean(error) || areas.isError}
      helperText={error ?? (areas.isError ? 'The areas could not be loaded.' : 'Who can see the issue follows its area.')}
    >
      <MenuItem value={NO_AREA}>No area</MenuItem>
      {rows.map((row) => (
        <MenuItem key={row.area.id} value={row.area.id} sx={{ pl: 2 + row.depth * 2 }}>
          {row.area.name}
        </MenuItem>
      ))}
    </TextField>
  );
}
