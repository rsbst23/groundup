import AddIcon from '@mui/icons-material/Add';
import DeleteOutlinedIcon from '@mui/icons-material/DeleteOutlined';
import Alert from '@mui/material/Alert';
import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import Checkbox from '@mui/material/Checkbox';
import Dialog from '@mui/material/Dialog';
import DialogActions from '@mui/material/DialogActions';
import DialogContent from '@mui/material/DialogContent';
import DialogTitle from '@mui/material/DialogTitle';
import FormControlLabel from '@mui/material/FormControlLabel';
import FormHelperText from '@mui/material/FormHelperText';
import IconButton from '@mui/material/IconButton';
import MenuItem from '@mui/material/MenuItem';
import Stack from '@mui/material/Stack';
import TextField from '@mui/material/TextField';
import Typography from '@mui/material/Typography';
import { useState, type ReactNode } from 'react';
import type { ScopeLevelDto, SettingDefinitionDto, SettingDefinitionRequest, SettingGroupDto } from '../../../api/types';
import { ErrorPanel } from '../../../components/ErrorPanel';
import {
  DATA_TYPES,
  DEPENDENCY_OPERATORS,
  definitionProblems,
  toDefinitionForm,
  toDefinitionRequest,
  type DefinitionForm,
} from './definitionForm';

interface DefinitionDialogProps {
  /** The definition to edit; undefined for a new one. */
  definition?: SettingDefinitionDto;
  groups: SettingGroupDto[];
  levels: ScopeLevelDto[];
  busy: boolean;
  error: unknown;
  onSubmit: (request: SettingDefinitionRequest) => void;
  onClose: () => void;
}

/**
 * A setting definition, new or edited (GU-91, requirement 6.2). Mount it per definition (a `key`):
 * the form starts from the definition. The API answers what the browser cannot check.
 */
export function DefinitionDialog({ definition, groups, levels, busy, error, onSubmit, onClose }: DefinitionDialogProps) {
  // A new setting can be set at every level until the admin narrows it
  const [form, setForm] = useState(() => toDefinitionForm(definition, levels.map((l) => l.id)));
  const problems = definitionProblems(form);
  const ready = Object.keys(problems).length === 0;
  const set = <K extends keyof DefinitionForm>(field: K, value: DefinitionForm[K]) => setForm((f) => ({ ...f, [field]: value }));
  const field = (name: keyof DefinitionForm, label: string, extra: { helperText?: string; type?: string; required?: boolean; multiline?: boolean } = {}) => (
    <TextField
      size="small"
      label={label}
      required={extra.required}
      type={extra.type}
      multiline={extra.multiline}
      minRows={extra.multiline ? 2 : undefined}
      value={form[name] as string}
      onChange={(event) => set(name, event.target.value as never)}
      error={problems[name] !== undefined}
      helperText={problems[name] ?? extra.helperText}
      fullWidth
    />
  );
  const flag = (name: keyof DefinitionForm, label: string) => (
    <FormControlLabel
      control={<Checkbox size="small" checked={form[name] as boolean} onChange={(event) => set(name, event.target.checked as never)} />}
      label={label}
    />
  );
  const setOption = (index: number, change: Partial<DefinitionForm['options'][number]>) =>
    set('options', form.options.map((o, i) => (i === index ? { ...o, ...change } : o)));

  return (
    <Dialog open onClose={busy ? undefined : onClose} fullWidth maxWidth="md">
      <DialogTitle>{definition ? `Edit ${definition.displayName}` : 'New setting'}</DialogTitle>
      <DialogContent>
        <Stack spacing={3} sx={{ mt: 1 }}>
          <Section title="Basics">
            <Stack direction="row" spacing={2}>
              {field('key', 'Key', { required: true, helperText: 'For example billing.invoice-prefix. Code reads the setting by it.' })}
              {field('displayName', 'Name', { required: true })}
            </Stack>
            {field('description', 'Description', { multiline: true })}
            <Stack direction="row" spacing={2}>
              <TextField select size="small" label="Group" value={form.groupId} onChange={(event) => set('groupId', event.target.value)} fullWidth>
                <MenuItem value="">No group</MenuItem>
                {groups.map((g) => (
                  <MenuItem key={g.id} value={g.id}>
                    {g.displayName}
                  </MenuItem>
                ))}
              </TextField>
              {field('category', 'Category', { helperText: 'A heading within the group.' })}
              {field('displayOrder', 'Order', { helperText: 'Lower comes first.' })}
            </Stack>
            <Stack direction="row" spacing={2}>
              <TextField
                select
                size="small"
                label="Data type"
                value={form.dataType}
                onChange={(event) => set('dataType', Number(event.target.value) as DefinitionForm['dataType'])}
                fullWidth
              >
                {DATA_TYPES.map((t) => (
                  <MenuItem key={t.value} value={t.value}>
                    {t.label}
                  </MenuItem>
                ))}
              </TextField>
              {field('defaultValue', 'Default value', {
                helperText: 'As stored: true or false, a number, an ISO date, or a JSON array for several values.',
              })}
              {field('placeholder', 'Placeholder')}
            </Stack>
          </Section>

          <Section title="Validation">
            {flag('isRequired', 'Required (cannot be cleared at System)')}
            <Stack direction="row" spacing={2}>
              {field('minValue', 'Minimum value')}
              {field('maxValue', 'Maximum value')}
              {field('minLength', 'Minimum length')}
              {field('maxLength', 'Maximum length')}
            </Stack>
            <Stack direction="row" spacing={2}>
              {field('regexPattern', 'Pattern (regular expression)')}
              {field('validationMessage', 'Message when the pattern does not match')}
            </Stack>
          </Section>

          <Section title="Options">
            <Typography variant="body2" color="text.secondary">
              With options, a value must be one of them (a list to pick from).
            </Typography>
            {form.options.map((option, index) => (
              <Stack key={index} direction="row" spacing={1} sx={{ alignItems: 'center' }} role="group" aria-label={`Option ${index + 1}`}>
                <TextField size="small" label="Value" value={option.value} onChange={(event) => setOption(index, { value: event.target.value })} />
                <TextField size="small" label="Label" value={option.label} onChange={(event) => setOption(index, { label: event.target.value })} />
                <TextField
                  size="small"
                  label="Order"
                  value={option.displayOrder}
                  onChange={(event) => setOption(index, { displayOrder: event.target.value })}
                  sx={{ width: 100 }}
                />
                <IconButton aria-label={`Remove option ${index + 1}`} onClick={() => set('options', form.options.filter((_, i) => i !== index))}>
                  <DeleteOutlinedIcon fontSize="small" />
                </IconButton>
              </Stack>
            ))}
            <Box>
              <Button
                size="small"
                startIcon={<AddIcon />}
                onClick={() => set('options', [...form.options, { value: '', label: '', displayOrder: String(form.options.length) }])}
              >
                Add option
              </Button>
            </Box>
            {flag('allowMultiple', 'Several values at once')}
            {problems.options && <FormHelperText error>{problems.options}</FormHelperText>}
          </Section>

          <Section title="Levels">
            <Typography variant="body2" color="text.secondary">
              Where a value can be set. A scope at an unticked level takes the value from the scopes above it.
            </Typography>
            <Stack direction="row" spacing={1} useFlexGap sx={{ flexWrap: 'wrap' }}>
              {levels.map((level) => (
                <FormControlLabel
                  key={level.id}
                  label={level.name}
                  control={
                    <Checkbox
                      size="small"
                      checked={form.allowedLevelIds.includes(level.id)}
                      onChange={(event) =>
                        set(
                          'allowedLevelIds',
                          event.target.checked ? [...form.allowedLevelIds, level.id] : form.allowedLevelIds.filter((id) => id !== level.id),
                        )
                      }
                    />
                  }
                />
              ))}
            </Stack>
            {form.allowedLevelIds.length === 0 && (
              <Alert severity="warning">No level: the value cannot be set anywhere, only the default applies.</Alert>
            )}
          </Section>

          <Section title="Visibility">
            <Stack direction="row" spacing={1} useFlexGap sx={{ flexWrap: 'wrap' }}>
              {flag('isVisible', 'Visible in the settings list')}
              {flag('isReadOnly', 'Read-only (set by the application)')}
              {flag('isSecret', 'Secret (never sent to the browser)')}
              {flag('isEncrypted', 'Encrypted at rest')}
            </Stack>
          </Section>

          <Section title="Depends on">
            <Typography variant="body2" color="text.secondary">
              Optional: the setting applies only when another setting matches.
            </Typography>
            <Stack direction="row" spacing={2}>
              {field('dependsOnKey', 'Other setting key')}
              <TextField
                select
                size="small"
                label="Operator"
                value={form.dependsOnOperator}
                onChange={(event) => set('dependsOnOperator', event.target.value)}
                disabled={form.dependsOnKey.trim() === ''}
                error={problems.dependsOnOperator !== undefined}
                helperText={problems.dependsOnOperator}
                fullWidth
              >
                <MenuItem value="">None</MenuItem>
                {DEPENDENCY_OPERATORS.map((op) => (
                  <MenuItem key={op} value={op}>
                    {op}
                  </MenuItem>
                ))}
              </TextField>
              <TextField
                size="small"
                label="Value"
                value={form.dependsOnValue}
                onChange={(event) => set('dependsOnValue', event.target.value)}
                disabled={form.dependsOnKey.trim() === ''}
                helperText={form.dependsOnOperator === 'In' ? 'Comma-separated values.' : undefined}
                fullWidth
              />
            </Stack>
          </Section>

          {Boolean(error) && <ErrorPanel error={error} title="Could not save the setting" />}
        </Stack>
      </DialogContent>
      <DialogActions>
        <Button onClick={onClose} disabled={busy}>
          Cancel
        </Button>
        <Button variant="contained" loading={busy} disabled={!ready} onClick={() => onSubmit(toDefinitionRequest(form))}>
          {definition ? 'Save' : 'Create'}
        </Button>
      </DialogActions>
    </Dialog>
  );
}

function Section({ title, children }: { title: string; children: ReactNode }) {
  return (
    <Stack spacing={1.5} role="group" aria-label={title}>
      <Typography variant="subtitle2">{title}</Typography>
      {children}
    </Stack>
  );
}
