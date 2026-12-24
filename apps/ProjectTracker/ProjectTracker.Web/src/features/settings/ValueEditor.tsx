import Button from '@mui/material/Button';
import Chip from '@mui/material/Chip';
import FormControlLabel from '@mui/material/FormControlLabel';
import MenuItem from '@mui/material/MenuItem';
import Stack from '@mui/material/Stack';
import Switch from '@mui/material/Switch';
import TextField from '@mui/material/TextField';
import Typography from '@mui/material/Typography';
import { useState } from 'react';
import { SettingDataType, type SettingDefinitionDto } from '../../api/types';
import { ErrorPanel } from '../../components/ErrorPanel';
import { editorProblem, fromEditorValue, toEditorValue, type EditorValue } from './editorValue';
import { typeText } from './settingDisplay';
import { fontFamilyMono } from '../../theme/tokens';

interface ValueEditorProps {
  definition: SettingDefinitionDto;
  /** The value set at this scope (null for none, or a secret). */
  value: string | null;
  /** Whether a value is set at this scope (Clear needs one; a secret shows "Set"). */
  hasValue: boolean;
  busy: boolean;
  error: unknown;
  onSave: (value: string) => void;
  /** Clears the value; omitted when the person lacks the delete right (GU-118), which hides Clear. */
  onClear?: () => void;
  /** Shown next to the buttons when the editor was opened from a row (Cancel). */
  onCancel?: () => void;
}

/**
 * The editor of one value by data type (GU-91 mockup 3): switch, number, text, option, several
 * options as chips, date, date and time, JSON; a secret is only replaced. Save sends the value; Clear
 * sends an empty one, so the scope inherits again. The server's message shows under the editor.
 */
export function ValueEditor({ definition, value, hasValue, busy, error, onSave, onClear, onCancel }: ValueEditorProps) {
  const [current, setCurrent] = useState<EditorValue>(() => toEditorValue(definition, value));
  const [replacing, setReplacing] = useState(!definition.isSecret || !hasValue);
  const problem = editorProblem(definition, current);

  return (
    <Stack spacing={1} sx={{ flexGrow: 1 }}>
      <Stack direction="row" spacing={1} sx={{ alignItems: 'center', flexWrap: 'wrap' }}>
        {definition.isSecret && !replacing ? (
          <>
            <Typography variant="body2">Set</Typography>
            <Button size="small" onClick={() => setReplacing(true)}>
              Replace…
            </Button>
          </>
        ) : (
          <Field definition={definition} value={current} onChange={setCurrent} />
        )}
        {replacing && (
          <Button variant="contained" size="small" loading={busy} disabled={problem !== null} onClick={() => onSave(fromEditorValue(definition, current))}>
            Save
          </Button>
        )}
        {hasValue && onClear && (
          <Button variant="outlined" size="small" disabled={busy} onClick={onClear}>
            Clear
          </Button>
        )}
        {onCancel && (
          <Button size="small" disabled={busy} onClick={onCancel}>
            Cancel
          </Button>
        )}
      </Stack>
      {replacing && problem && typeof current === 'string' && current.trim() !== '' && (
        <Typography variant="caption" color="warning.main">
          {problem}
        </Typography>
      )}
      {error ? <ErrorPanel error={error} title={`Could not save ${definition.displayName}`} /> : null}
    </Stack>
  );
}

function Field({ definition, value, onChange }: { definition: SettingDefinitionDto; value: EditorValue; onChange: (value: EditorValue) => void }) {
  const label = definition.displayName;
  if (definition.allowMultiple) {
    const selected = Array.isArray(value) ? value : [];
    return (
      <TextField
        select
        size="small"
        label={label}
        value={selected}
        sx={{ minWidth: 260 }}
        slotProps={{
          select: {
            multiple: true,
            renderValue: (values) => (
              <Stack direction="row" spacing={0.5} sx={{ flexWrap: 'wrap' }}>
                {(values as string[]).map((v) => (
                  <Chip key={v} size="small" label={definition.options.find((o) => o.value === v)?.label ?? v} />
                ))}
              </Stack>
            ),
          },
        }}
        onChange={(event) => {
          const next = event.target.value as unknown;
          onChange(typeof next === 'string' ? next.split(',') : (next as string[]));
        }}
      >
        {definition.options.map((o) => (
          <MenuItem key={o.value} value={o.value}>
            {o.label}
          </MenuItem>
        ))}
      </TextField>
    );
  }
  if (definition.dataType === SettingDataType.Bool) {
    return (
      <FormControlLabel
        control={<Switch checked={value === true} onChange={(event) => onChange(event.target.checked)} />}
        label={value === true ? 'On' : 'Off'}
        aria-label={label}
      />
    );
  }
  const text = typeof value === 'string' ? value : '';
  if (definition.options.length > 0) {
    return (
      <TextField select size="small" label={label} value={text} onChange={(event) => onChange(event.target.value)} sx={{ minWidth: 200 }}>
        {definition.options.map((o) => (
          <MenuItem key={o.value} value={o.value}>
            {o.label}
          </MenuItem>
        ))}
      </TextField>
    );
  }
  switch (definition.dataType) {
    case SettingDataType.Int:
    case SettingDataType.Long:
    case SettingDataType.Decimal:
      return (
        <TextField
          size="small"
          label={label}
          value={text}
          onChange={(event) => onChange(event.target.value)}
          helperText={typeText(definition)}
          slotProps={{ htmlInput: { inputMode: definition.dataType === SettingDataType.Decimal ? 'decimal' : 'numeric' } }}
          sx={{ width: 200 }}
        />
      );
    case SettingDataType.Date:
      return (
        <TextField size="small" type="date" label={label} value={text} onChange={(event) => onChange(event.target.value)} slotProps={{ inputLabel: { shrink: true } }} />
      );
    case SettingDataType.DateTime:
      return (
        <TextField
          size="small"
          type="datetime-local"
          label={label}
          value={text}
          onChange={(event) => onChange(event.target.value)}
          helperText="Your local time; stored in UTC"
          slotProps={{ inputLabel: { shrink: true } }}
        />
      );
    case SettingDataType.Json:
      return (
        <TextField
          multiline
          minRows={3}
          size="small"
          label={label}
          value={text}
          onChange={(event) => onChange(event.target.value)}
          slotProps={{ htmlInput: { style: { fontFamily: fontFamilyMono } } }}
          sx={{ minWidth: 360 }}
        />
      );
    default:
      return (
        <TextField
          size="small"
          type={definition.isSecret ? 'password' : 'text'}
          label={definition.isSecret ? `New ${label}` : label}
          value={text}
          onChange={(event) => onChange(event.target.value)}
          helperText={definition.maxLength !== null ? `${text.length} / ${definition.maxLength}` : undefined}
          sx={{ minWidth: 260 }}
        />
      );
  }
}
