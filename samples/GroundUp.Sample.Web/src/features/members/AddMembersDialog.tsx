import Alert from '@mui/material/Alert';
import Button from '@mui/material/Button';
import Checkbox from '@mui/material/Checkbox';
import Dialog from '@mui/material/Dialog';
import DialogActions from '@mui/material/DialogActions';
import DialogContent from '@mui/material/DialogContent';
import DialogTitle from '@mui/material/DialogTitle';
import List from '@mui/material/List';
import ListItem from '@mui/material/ListItem';
import ListItemButton from '@mui/material/ListItemButton';
import ListItemIcon from '@mui/material/ListItemIcon';
import ListItemText from '@mui/material/ListItemText';
import MenuItem from '@mui/material/MenuItem';
import Stack from '@mui/material/Stack';
import TablePagination from '@mui/material/TablePagination';
import TextField from '@mui/material/TextField';
import Typography from '@mui/material/Typography';
import { useQuery } from '@tanstack/react-query';
import { useState } from 'react';
import { PAGE_SIZE } from '../../api/paging';
import type { AddableMemberDto, AddMemberOutcomeDto } from '../../api/types';
import { ErrorPanel } from '../../components/ErrorPanel';
import { SEARCH_DEBOUNCE_MS, useDebouncedCallback } from '../list/debounce';
import { addOutcomeSummary, failedOutcomes, toggleAll } from './addMembers';
import { grantableRolesQueryOptions, memberCandidatesQueryOptions } from './membersQuery';

interface AddMembersDialogProps {
  open: boolean;
  scopeKey: string;
  scopeName: string;
  /** Where the people offered come from, for the hint ("System, Acme and Acme West"). */
  sourceText: string;
  busy: boolean;
  /** Adds the people; resolves with each person's outcome. */
  onAdd: (userIds: string[], roleId: string | undefined) => Promise<AddMemberOutcomeDto[]>;
  onClose: () => void;
}

/**
 * Bulk add (GU-105 task 13, mockup 3): pick people who are members of a scope above and not here yet,
 * optionally a role for all of them. Those who can be added are; the dialog then lists who failed and
 * why, and closes on its own when everyone was added.
 */
export function AddMembersDialog(props: AddMembersDialogProps) {
  const { open, scopeKey, scopeName, sourceText, busy, onAdd, onClose } = props;
  const [text, setText] = useState('');
  const [query, setQuery] = useState({ page: 1, q: '' });
  const debounced = useDebouncedCallback((value: string) => setQuery({ page: 1, q: value.trim() }), SEARCH_DEBOUNCE_MS);
  const [picked, setPicked] = useState<Map<string, AddableMemberDto>>(new Map());
  const [roleId, setRoleId] = useState('');
  const [outcomes, setOutcomes] = useState<AddMemberOutcomeDto[] | null>(null);
  const [error, setError] = useState<unknown>(null);
  const candidates = useQuery({ ...memberCandidatesQueryOptions(scopeKey, query), enabled: open });
  const items = candidates.data?.items ?? [];
  const pageIds = items.map((c) => c.userId);
  const allPicked = pageIds.length > 0 && pageIds.every((id) => picked.has(id));
  // The roles the caller may give here, as the API decides (also for someone managing from above)
  const grantable = useQuery(grantableRolesQueryOptions(scopeKey, open));
  const choices = grantable.data ?? [];

  const toggle = (candidate: AddableMemberDto) =>
    setPicked((previous) => {
      const next = new Map(previous);
      if (!next.delete(candidate.userId)) {
        next.set(candidate.userId, candidate);
      }
      return next;
    });

  const submit = async () => {
    setError(null);
    try {
      const result = await onAdd([...picked.keys()], roleId || undefined);
      const failed = failedOutcomes(result);
      if (failed.length === 0) {
        onClose();
        return;
      }
      setOutcomes(result);
      // Keep only the people who were not added, so they can be tried again
      setPicked((previous) => new Map([...previous].filter(([id]) => failed.some((o) => o.userId === id && !o.added))));
    } catch (caught) {
      setError(caught);
    }
  };

  const nameOf = (userId: string) => {
    const known = picked.get(userId);
    return known ? known.displayName || known.email : userId;
  };

  return (
    <Dialog open={open} onClose={busy ? undefined : onClose} fullWidth maxWidth="sm">
      <DialogTitle>Add members to {scopeName}</DialogTitle>
      <DialogContent>
        <Typography variant="body2" color="text.secondary" gutterBottom>
          Pick people who are members of {sourceText} and not here yet.
        </Typography>
        <TextField
          fullWidth
          size="small"
          placeholder="Search by name or email"
          value={text}
          onChange={(event) => {
            setText(event.target.value);
            debounced.call(event.target.value);
          }}
          sx={{ my: 1 }}
        />
        {candidates.isError && <ErrorPanel error={candidates.error} title="Could not load the people" />}
        <List dense disablePadding>
          {items.length > 0 && (
            <ListItem disablePadding>
              <ListItemButton onClick={() => setPicked((previous) => toggleAll(previous, items, !allPicked))}>
                <ListItemIcon>
                  <Checkbox edge="start" size="small" checked={allPicked} tabIndex={-1} disableRipple />
                </ListItemIcon>
                <ListItemText primary={`Select all on this page (${items.length})`} slotProps={{ primary: { sx: { fontWeight: 500 } } }} />
              </ListItemButton>
            </ListItem>
          )}
          {items.map((candidate) => (
            <ListItem key={candidate.userId} disablePadding secondaryAction={
              <Typography variant="caption" color="text.secondary">
                {candidate.memberOfName}
              </Typography>
            }>
              <ListItemButton onClick={() => toggle(candidate)} disabled={busy}>
                <ListItemIcon>
                  <Checkbox edge="start" size="small" checked={picked.has(candidate.userId)} tabIndex={-1} disableRipple />
                </ListItemIcon>
                <ListItemText primary={candidate.displayName || candidate.email} secondary={candidate.email} />
              </ListItemButton>
            </ListItem>
          ))}
        </List>
        {!candidates.isPending && items.length === 0 && !candidates.isError && (
          <Typography variant="body2" color="text.secondary" sx={{ my: 2 }}>
            {query.q ? 'Nobody matches.' : `Everyone who can be added is already in ${scopeName}.`}
          </Typography>
        )}
        {(candidates.data?.totalRecords ?? 0) > PAGE_SIZE && (
          <TablePagination
            component="div"
            count={candidates.data?.totalRecords ?? 0}
            page={query.page - 1}
            rowsPerPage={PAGE_SIZE}
            rowsPerPageOptions={[PAGE_SIZE]}
            onPageChange={(_, page) => setQuery((previous) => ({ ...previous, page: page + 1 }))}
          />
        )}
        <Stack direction="row" spacing={2} sx={{ mt: 2, alignItems: 'center' }}>
          <TextField
            select
            size="small"
            label="Give them a role (optional)"
            value={roleId}
            onChange={(event) => setRoleId(event.target.value)}
            sx={{ minWidth: 260 }}
            disabled={grantable.isPending || choices.length === 0}
            helperText={grantable.isSuccess && choices.length === 0 ? 'You cannot give any role here.' : ' '}
          >
            <MenuItem value="">
              <em>No role</em>
            </MenuItem>
            {choices.map((role) => (
              <MenuItem key={role.id} value={role.id}>
                {role.name}
              </MenuItem>
            ))}
          </TextField>
        </Stack>
        {outcomes && (
          <Alert severity="warning" sx={{ mt: 2 }}>
            {addOutcomeSummary(outcomes)}
            <ul style={{ margin: '4px 0 0', paddingLeft: 20 }}>
              {failedOutcomes(outcomes).map((o) => (
                <li key={o.userId}>
                  <strong>{nameOf(o.userId)}</strong>
                  {o.added ? ' was added, but did not get the role: ' : ': '}
                  {o.message ?? o.errorCode ?? 'failed'}
                </li>
              ))}
            </ul>
          </Alert>
        )}
        {Boolean(error) && <ErrorPanel error={error} title="Could not add the people" />}
      </DialogContent>
      <DialogActions>
        <Button onClick={onClose} disabled={busy}>
          {outcomes ? 'Close' : 'Cancel'}
        </Button>
        <Button variant="contained" loading={busy} disabled={picked.size === 0} onClick={() => void submit()}>
          {picked.size === 1 ? 'Add 1 person' : `Add ${picked.size} people`}
        </Button>
      </DialogActions>
    </Dialog>
  );
}
