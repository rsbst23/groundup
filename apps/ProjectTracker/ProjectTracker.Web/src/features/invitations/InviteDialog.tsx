import Alert from '@mui/material/Alert';
import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import Chip from '@mui/material/Chip';
import Dialog from '@mui/material/Dialog';
import DialogActions from '@mui/material/DialogActions';
import DialogContent from '@mui/material/DialogContent';
import DialogTitle from '@mui/material/DialogTitle';
import Stack from '@mui/material/Stack';
import Table from '@mui/material/Table';
import TableBody from '@mui/material/TableBody';
import TableCell from '@mui/material/TableCell';
import TableHead from '@mui/material/TableHead';
import TableRow from '@mui/material/TableRow';
import TextField from '@mui/material/TextField';
import Typography from '@mui/material/Typography';
import { useState } from 'react';
import { MaxInvitationEmails, type CreateInvitationsRequest, type InvitationBatchItemDto } from '../../api/types';
import { CopyLinkField } from '../../components/CopyLinkField';
import { ErrorPanel } from '../../components/ErrorPanel';
import { endOfLocalDayIso, todayLocal } from '../common/dates';
import { RoleSelect } from '../common/RoleSelect';
import { invitationOutcomeLabel, parseEmails } from './invitationsQuery';

interface InviteDialogProps {
  open: boolean;
  busy: boolean;
  error: unknown;
  /** The results once sent: the dialog shows them instead of the form. */
  results: InvitationBatchItemDto[] | undefined;
  onSubmit: (request: CreateInvitationsRequest) => void;
  onClose: () => void;
}

/** Emails (one or several), one role and an optional earlier expiry; then each email's result. */
export function InviteDialog({ open, busy, error, results, onSubmit, onClose }: InviteDialogProps) {
  const [text, setText] = useState('');
  const [roleId, setRoleId] = useState('');
  const [expiryDay, setExpiryDay] = useState('');

  const { emails, invalid } = parseEmails(text);
  const emailsError =
    invalid.length > 0
      ? `Not an email address: ${invalid.join(', ')}`
      : emails.length > MaxInvitationEmails
        ? `At most ${MaxInvitationEmails} at once (${emails.length} given).`
        : null;
  const expiresAt = expiryDay ? endOfLocalDayIso(expiryDay) : null;
  const expiryError = expiryDay && !expiresAt ? 'Not a valid date.' : null;
  const ready = emails.length > 0 && !emailsError && roleId !== '' && !expiryError;

  return (
    <Dialog open={open} onClose={busy ? undefined : onClose} fullWidth maxWidth="md">
      <DialogTitle>Invite people</DialogTitle>
      {results ? (
        <>
          <DialogContent>
            <ResultTable results={results} />
          </DialogContent>
          <DialogActions>
            <Button variant="contained" onClick={onClose}>
              Done
            </Button>
          </DialogActions>
        </>
      ) : (
        <>
          <DialogContent>
            <Stack spacing={2} sx={{ mt: 1 }}>
              <TextField
                label="Emails"
                size="small"
                required
                autoFocus
                multiline
                minRows={3}
                value={text}
                onChange={(event) => setText(event.target.value)}
                error={emailsError !== null}
                helperText={
                  emailsError ??
                  'One per line, or separated by commas. Each person gets an email with a link to join; after sending, you can copy each link here.'
                }
              />
              <RoleSelect value={roleId} onChange={setRoleId} helperText="The role they get when they accept." />
              <TextField
                label="Expires (optional)"
                size="small"
                type="date"
                value={expiryDay}
                onChange={(event) => setExpiryDay(event.target.value)}
                error={expiryError !== null}
                helperText={expiryError ?? 'Only shortens the configured lifetime (7 days by default). The end of that day.'}
                slotProps={{ inputLabel: { shrink: true }, htmlInput: { min: todayLocal() } }}
              />
              {Boolean(error) && <ErrorPanel error={error} title="Could not send the invitations" />}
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
              onClick={() => onSubmit({ emails, roleId, ...(expiresAt ? { expiresAt } : {}) })}
            >
              {emails.length > 1 ? `Send ${emails.length} invitations` : 'Send invitation'}
            </Button>
          </DialogActions>
        </>
      )}
    </Dialog>
  );
}

function ResultTable({ results }: { results: InvitationBatchItemDto[] }) {
  const created = results.filter((result) => result.outcome === 'created').length;
  return (
    <Stack spacing={2}>
      <Typography>
        {created === results.length
          ? created === 1
            ? 'The invitation was sent.'
            : `All ${created} invitations were sent.`
          : `${created} of ${results.length} invitations sent.`}
        {import.meta.env.DEV && created > 0 && ' In Development no email goes out: open the Mailbox page to see them and their links.'}
      </Typography>
      {created > 0 && (
        <Alert severity="info">
          Copy each link now and send it to the person: it is not shown again, and it works only for their email. Resend gives
          a new one.
        </Alert>
      )}
      <Table size="small" aria-label="Invitation results">
        <TableHead>
          <TableRow>
            <TableCell>Email</TableCell>
            <TableCell>Result</TableCell>
          </TableRow>
        </TableHead>
        <TableBody>
          {results.map((result) => (
            <TableRow key={result.email}>
              <TableCell>{result.email}</TableCell>
              <TableCell>
                <Chip
                  size="small"
                  variant="outlined"
                  color={result.outcome === 'created' ? 'success' : result.outcome === 'refused' || result.outcome === 'invalid' ? 'error' : 'default'}
                  label={invitationOutcomeLabel[result.outcome]}
                />
                {result.message && result.outcome === 'refused' && (
                  <Typography variant="body2" color="text.secondary" component="span" sx={{ ml: 1 }}>
                    {result.message}
                  </Typography>
                )}
                {result.acceptUrl && (
                  <Box sx={{ mt: 1 }}>
                    <CopyLinkField url={result.acceptUrl} label={`Link for ${result.email}`} />
                  </Box>
                )}
              </TableCell>
            </TableRow>
          ))}
        </TableBody>
      </Table>
    </Stack>
  );
}
