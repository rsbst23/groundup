import Autocomplete from '@mui/material/Autocomplete';
import TextField from '@mui/material/TextField';
import { useQuery } from '@tanstack/react-query';
import { useState } from 'react';
import type { ScopePersonDto } from '../../api/issues';
import { SEARCH_DEBOUNCE_MS, useDebouncedCallback } from '../list/debounce';
import { matchesTyped } from './issueForm';
import { assigneesQueryOptions } from './issuesQuery';

interface AssigneePickerProps {
  projectId: string;
  /** The issue's area (GU-40): only people who could see the issue there are offered. */
  areaId: string | null;
  value: ScopePersonDto | null;
  onChange: (person: ScopePersonDto | null) => void;
  disabled?: boolean;
  /** The API's field error for `assigneeId`. */
  error?: string;
}

/**
 * The assignee (D3, D8): the project's members, searched by name on the server as the person types. Someone
 * who can open the project only through its access level is not offered; add them on its Members page first.
 * A former member who is still assigned stays shown. Someone who could not see the issue in its area is not offered
 * (GU-40); the API refuses them too.
 */
export function AssigneePicker({ projectId, areaId, value, onChange, disabled, error }: AssigneePickerProps) {
  const [search, setSearch] = useState('');
  const [open, setOpen] = useState(false);
  const typed = useDebouncedCallback((text: string) => setSearch(text), SEARCH_DEBOUNCE_MS);
  const people = useQuery({ ...assigneesQueryOptions(projectId, areaId, search), enabled: open && !disabled });
  const found = people.data ?? [];
  // The current assignee is an option even when the page of names does not have them
  const options = value && !found.some((p) => p.userId === value.userId) ? [value, ...found] : found;
  return (
    <Autocomplete
      size="small"
      open={open}
      onOpen={() => setOpen(true)}
      onClose={() => setOpen(false)}
      value={value}
      options={options}
      disabled={disabled}
      loading={people.isFetching}
      // The server filters by name; the current assignee (kept among the options) is shown only when it matches too
      filterOptions={(all, state) => all.filter((person) => person.userId !== value?.userId || matchesTyped(person, state.inputValue))}
      getOptionLabel={(person) => person.displayName}
      isOptionEqualToValue={(option, chosen) => option.userId === chosen.userId}
      onChange={(_, person) => onChange(person)}
      onInputChange={(_, text, reason) => {
        if (reason === 'input') {
          typed.call(text);
        } else if (reason === 'clear' || reason === 'reset') {
          typed.cancel();
          setSearch('');
        }
      }}
      noOptionsText={people.isError ? 'The members could not be loaded.' : 'No member of the project who can see the issue here has that name.'}
      renderInput={(params) => (
        <TextField
          {...params}
          label="Assignee"
          placeholder="Unassigned"
          error={Boolean(error)}
          helperText={error ?? 'A member of the project (its Members page).'}
        />
      )}
    />
  );
}
