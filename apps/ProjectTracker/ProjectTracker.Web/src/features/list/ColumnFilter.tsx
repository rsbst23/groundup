// Lucide's ListFilter, renamed: this file's ListFilter is the filter type
import { ListFilter as FilterIcon } from 'lucide-react';
import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import Checkbox from '@mui/material/Checkbox';
import Chip from '@mui/material/Chip';
import FormControlLabel from '@mui/material/FormControlLabel';
import FormGroup from '@mui/material/FormGroup';
import IconButton from '@mui/material/IconButton';
import Popover from '@mui/material/Popover';
import Radio from '@mui/material/Radio';
import RadioGroup from '@mui/material/RadioGroup';
import Stack from '@mui/material/Stack';
import TextField from '@mui/material/TextField';
import Typography from '@mui/material/Typography';
import { useQuery } from '@tanstack/react-query';
import { useState } from 'react';
import { SEARCH_DEBOUNCE_MS, useDebouncedCallback } from './debounce';
import {
  chipText,
  isActive,
  ME,
  NONE,
  UNASSIGNED,
  type FilterValue,
  type FilterValues,
  type ListFilter,
  type RangeValue,
} from './listFilters';

/** A person a member filter offers: the API's id and the name shown. */
export interface FilterPerson {
  userId: string;
  displayName: string;
}

/** A query the list runs for a member filter: its cache key and how to fetch. */
export interface PeopleQuery {
  queryKey: readonly unknown[];
  queryFn: (context: { signal: AbortSignal }) => Promise<FilterPerson[]>;
}

/**
 * Where a member filter's people come from (GU-92B): the page knows the scope, so it supplies them. `search`
 * gives the panel's choices (up to 20, by name); `names` the names of the people a chip shows, by id.
 */
export interface PeopleSource {
  search: (text: string) => PeopleQuery;
  names: (ids: string[]) => PeopleQuery;
}

/** An item a choice filter offers (an area): the API's id, the name shown and how far in it is indented. */
export interface FilterChoice {
  value: string;
  label: string;
  depth?: number;
}

/** A change of one filter; undefined clears it. `replace` while typing, so each key press is not a history entry. */
export type FilterChange = (param: string, value: FilterValue | undefined, options?: { replace?: boolean }) => void;

interface ColumnFilterButtonProps {
  filter: ListFilter;
  value: FilterValue | undefined;
  onChange: FilterChange;
  people?: PeopleSource;
  /** A choice filter's items; the page knows them. */
  choices?: readonly FilterChoice[];
}

/**
 * The funnel in a column's header (GU-92B, R4): grey, or the primary colour while the column is filtered. It opens
 * the filter's panel under the header; Escape or a click outside closes it, and the focus goes back to the button.
 */
export function ColumnFilterButton({ filter, value, onChange, people, choices }: ColumnFilterButtonProps) {
  const [anchor, setAnchor] = useState<HTMLElement | null>(null);
  const active = isActive(value);
  return (
    <>
      <IconButton
        size="small"
        aria-label={`Filter ${filter.label}`}
        aria-haspopup="dialog"
        aria-expanded={anchor !== null}
        color={active ? 'primary' : 'default'}
        onClick={(event) => setAnchor(event.currentTarget)}
        sx={{ ml: 0.25, p: 0.25, color: active ? undefined : 'text.disabled' }}
      >
        <FilterIcon size="1em" />
      </IconButton>
      <Popover
        open={anchor !== null}
        anchorEl={anchor}
        onClose={() => setAnchor(null)}
        anchorOrigin={{ vertical: 'bottom', horizontal: 'left' }}
        slotProps={{ paper: { role: 'dialog', 'aria-label': `Filter ${filter.label}` } }}
      >
        <Box sx={{ p: 2, minWidth: 220, maxWidth: 300 }}>
          <Typography variant="subtitle2" component="h3" sx={{ mb: 1 }}>
            {filter.label}
          </Typography>
          <FilterPanel filter={filter} value={value} onChange={onChange} people={people} choices={choices} />
          <Button size="small" sx={{ mt: 1 }} disabled={!active} onClick={() => onChange(filter.param, undefined)}>
            Clear
          </Button>
        </Box>
      </Popover>
    </>
  );
}

function FilterPanel({ filter, value, onChange, people, choices }: ColumnFilterButtonProps) {
  switch (filter.kind) {
    case 'values': {
      const ticked = new Set(Array.isArray(value) ? value : []);
      return (
        <FormGroup>
          {filter.options.map((option) => (
            <FormControlLabel
              key={option.value}
              label={option.label}
              control={
                <Checkbox
                  size="small"
                  checked={ticked.has(option.value)}
                  onChange={(event) => onChange(filter.param, toggle(filter.options.map((o) => o.value), ticked, option.value, event.target.checked))}
                />
              }
            />
          ))}
        </FormGroup>
      );
    }
    case 'contains':
      return <ContainsPanel filter={filter} value={typeof value === 'string' ? value : ''} onChange={onChange} />;
    case 'range': {
      const range = (value ?? {}) as RangeValue;
      const set = (next: RangeValue) => onChange(filter.param, next.from || next.to ? next : undefined);
      return (
        <Stack spacing={1.5}>
          <TextField
            size="small"
            type="date"
            label="From"
            value={range.from ?? ''}
            onChange={(event) => set({ ...range, from: event.target.value || undefined })}
            slotProps={{ inputLabel: { shrink: true } }}
          />
          <TextField
            size="small"
            type="date"
            label="To (included)"
            value={range.to ?? ''}
            onChange={(event) => set({ ...range, to: event.target.value || undefined })}
            slotProps={{ inputLabel: { shrink: true } }}
          />
        </Stack>
      );
    }
    case 'flag':
      return (
        <RadioGroup
          value={value === true ? 'yes' : value === false ? 'no' : 'any'}
          onChange={(event) => onChange(filter.param, event.target.value === 'any' ? undefined : event.target.value === 'yes')}
        >
          <FormControlLabel value="any" control={<Radio size="small" />} label="Any" />
          <FormControlLabel value="yes" control={<Radio size="small" />} label={filter.yes} />
          <FormControlLabel value="no" control={<Radio size="small" />} label={filter.no} />
        </RadioGroup>
      );
    case 'member':
      return <MemberPanel filter={filter} value={Array.isArray(value) ? value : []} onChange={onChange} people={people} />;
    case 'choice': {
      const ticked = new Set(Array.isArray(value) ? value : []);
      const order = [NONE, ...(choices ?? []).map((choice) => choice.value.toLowerCase())];
      const set = (item: string, on: boolean) => onChange(filter.param, toggle(order, ticked, item, on));
      return (
        <FormGroup>
          <FormControlLabel label={filter.none} control={<Checkbox size="small" checked={ticked.has(NONE)} onChange={(e) => set(NONE, e.target.checked)} />} />
          {(choices ?? []).map((choice) => (
            <FormControlLabel
              key={choice.value}
              label={choice.label}
              sx={{ pl: (choice.depth ?? 0) * 2 }}
              control={<Checkbox size="small" checked={ticked.has(choice.value.toLowerCase())} onChange={(e) => set(choice.value.toLowerCase(), e.target.checked)} />}
            />
          ))}
        </FormGroup>
      );
    }
  }
}

/** The ticked values after one change, in the options' order; undefined when none is left. */
function toggle(order: string[], ticked: Set<string>, item: string, on: boolean): string[] | undefined {
  const next = new Set(ticked);
  if (on) {
    next.add(item);
  } else {
    next.delete(item);
  }
  const values = [...order.filter((o) => next.has(o)), ...[...next].filter((o) => !order.includes(o))];
  return values.length > 0 ? values : undefined;
}

function ContainsPanel({ filter, value, onChange }: { filter: ListFilter; value: string; onChange: FilterChange }) {
  const [typed, setTyped] = useState(value);
  const apply = useDebouncedCallback((text: string) => onChange(filter.param, text.trim() || undefined, { replace: true }), SEARCH_DEBOUNCE_MS);
  return (
    <TextField
      size="small"
      autoFocus
      label="Contains"
      value={typed}
      onChange={(event) => {
        setTyped(event.target.value);
        apply.call(event.target.value);
      }}
      slotProps={{ htmlInput: { maxLength: 200 } }}
    />
  );
}

function MemberPanel({ filter, value, onChange, people }: { filter: ListFilter; value: string[]; onChange: FilterChange; people?: PeopleSource }) {
  const [typed, setTyped] = useState('');
  const [text, setText] = useState('');
  const search = useDebouncedCallback((next: string) => setText(next.trim()), SEARCH_DEBOUNCE_MS);
  const found = useQuery({ ...(people?.search(text) ?? disabledQuery), enabled: people !== undefined });
  const ids = value.filter((item) => item !== UNASSIGNED && item !== ME);
  const named = useQuery({ ...(people?.names(ids) ?? disabledQuery), enabled: people !== undefined && ids.length > 0 });
  const ticked = new Set(value);
  // The people ticked stay offered while the search shows others
  const shown = [
    ...(named.data ?? []).filter((person) => !(found.data ?? []).some((p) => p.userId === person.userId)),
    ...(found.data ?? []),
  ];
  const set = (item: string, on: boolean) => onChange(filter.param, toggle([UNASSIGNED, ME], ticked, item, on));
  return (
    <Stack spacing={1}>
      <TextField
        size="small"
        autoFocus
        label="Search people"
        value={typed}
        onChange={(event) => {
          setTyped(event.target.value);
          search.call(event.target.value);
        }}
      />
      <FormGroup>
        <FormControlLabel label="Unassigned" control={<Checkbox size="small" checked={ticked.has(UNASSIGNED)} onChange={(e) => set(UNASSIGNED, e.target.checked)} />} />
        <FormControlLabel label="Me" control={<Checkbox size="small" checked={ticked.has(ME)} onChange={(e) => set(ME, e.target.checked)} />} />
        {shown.map((person) => (
          <FormControlLabel
            key={person.userId}
            label={person.displayName}
            control={<Checkbox size="small" checked={ticked.has(person.userId.toLowerCase())} onChange={(e) => set(person.userId.toLowerCase(), e.target.checked)} />}
          />
        ))}
      </FormGroup>
      {found.isError && (
        <Typography variant="body2" color="error">
          The people could not be loaded.
        </Typography>
      )}
    </Stack>
  );
}

const disabledQuery: PeopleQuery = { queryKey: ['filter-people', 'none'], queryFn: async () => [] };

interface FilterChipsProps {
  filters: readonly ListFilter[];
  values: FilterValues | undefined;
  onChange: FilterChange;
  onClearAll: () => void;
  people?: Record<string, PeopleSource>;
  /** A choice filter's items by its `param`; undefined while they load. */
  choices?: Record<string, readonly FilterChoice[] | undefined>;
}

/**
 * The active filters as chips above the table (GU-92B, R5), in the columns' order: the × clears one, Clear filters
 * all of them (not the search or the sort). Nothing is shown when nothing is filtered.
 */
export function FilterChips({ filters, values, onChange, onClearAll, people, choices }: FilterChipsProps) {
  const active = filters.filter((filter) => isActive(values?.[filter.param]));
  if (active.length === 0) {
    return null;
  }
  return (
    <Stack direction="row" spacing={1} useFlexGap sx={{ flexWrap: 'wrap', alignItems: 'center', mb: 1 }} aria-label="Active filters">
      {active.map((filter) => (
        <FilterChip
          key={filter.param}
          filter={filter}
          value={values![filter.param]!}
          onDelete={() => onChange(filter.param, undefined)}
          people={people?.[filter.param]}
          choices={choices?.[filter.param]}
        />
      ))}
      <Button size="small" onClick={onClearAll}>
        Clear filters
      </Button>
    </Stack>
  );
}

interface FilterChipProps {
  filter: ListFilter;
  value: FilterValue;
  onDelete: () => void;
  people?: PeopleSource;
  choices?: readonly FilterChoice[];
}

function FilterChip({ filter, value, onDelete, people, choices }: FilterChipProps) {
  const ids = filter.kind === 'member' && Array.isArray(value) ? value.filter((item) => item !== UNASSIGNED && item !== ME) : [];
  const named = useQuery({ ...(people?.names(ids) ?? disabledQuery), enabled: people !== undefined && ids.length > 0 });
  const names = new Map((named.data ?? []).map((person) => [person.userId.toLowerCase(), person.displayName]));
  // Until the names (or a choice filter's items) arrive, the chip waits instead of saying they were removed
  const label =
    filter.kind === 'choice'
      ? choices === undefined
        ? `${filter.label}: …`
        : chipText(filter, value, new Map(choices.map((choice) => [choice.value.toLowerCase(), choice.label])))
      : ids.length > 0 && named.isPending && people !== undefined
        ? `${filter.label}: …`
        : chipText(filter, value, names);
  return <Chip size="small" color="primary" variant="outlined" label={label} onDelete={onDelete} />;
}
