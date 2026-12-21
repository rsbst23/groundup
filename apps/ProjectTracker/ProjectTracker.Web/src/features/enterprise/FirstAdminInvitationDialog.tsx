import Alert from '@mui/material/Alert';
import Button from '@mui/material/Button';
import Dialog from '@mui/material/Dialog';
import DialogActions from '@mui/material/DialogActions';
import DialogContent from '@mui/material/DialogContent';
import DialogTitle from '@mui/material/DialogTitle';
import Link from '@mui/material/Link';
import Stack from '@mui/material/Stack';
import TextField from '@mui/material/TextField';
import Typography from '@mui/material/Typography';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useState } from 'react';
import {
  getEnterpriseRealmStatus,
  getFirstAdminInvitation,
  inviteFirstAdmin,
  resendFirstAdminInvitation,
  revokeFirstAdminInvitation,
} from '../../api/enterprise';
import { ApiError, fieldErrorsFor } from '../../api/errors';
import { invitationStatusLabel } from '../../api/labels';
import type { InvitationDto } from '../../api/types';
import { CopyLinkField } from '../../components/CopyLinkField';
import { ErrorPanel } from '../../components/ErrorPanel';
import { formatDateTime } from '../common/dates';
import { firstAdminActions, registrationText } from './firstAdmin';
import { createdByMeKey } from './useEnterpriseCreation';

const EMAIL_MAX = 320;
const FIELDS = ['email'] as const;

interface FirstAdminInvitationDialogProps {
  tenantId: string;
  organizationName: string;
  onClose: () => void;
}

/**
 * An enterprise organization's first-admin invitation, for System Admins and, until a first admin joins, the organization's
 * creator (GU-69): its status, Resend and Revoke
 * while it is pending or expired, and Invite with a new email after a revoke. Once the first admin has joined, the
 * organization's own admins invite everyone else, and the dialog shows the realm's registration and its console (part 2).
 * The link of an invitation just sent or resent is shown once, to copy (part 3).
 */
export function FirstAdminInvitationDialog({ tenantId, organizationName, onClose }: FirstAdminInvitationDialogProps) {
  const queryClient = useQueryClient();
  const queryKey = ['enterprise', 'first-admin', tenantId] as const;
  const [email, setEmail] = useState('');
  const [notice, setNotice] = useState<string | null>(null);
  // The link of an invitation just sent, shown once (GU-69 part 3)
  const [link, setLink] = useState<string | null>(null);

  const invitation = useQuery({
    queryKey,
    // 404 means it has none (an organization created before GU-69, or never invited)
    queryFn: async ({ signal }) => {
      try {
        return await getFirstAdminInvitation(tenantId, signal);
      } catch (error) {
        if (error instanceof ApiError && error.status === 404) {
          return null;
        }
        throw error;
      }
    },
  });

  const settle = (message: string) => async (data?: InvitationDto | void) => {
    setNotice(message);
    if (data) {
      queryClient.setQueryData(queryKey, data);
    }
    await queryClient.invalidateQueries({ queryKey });
    await queryClient.invalidateQueries({ queryKey: createdByMeKey });
  };
  const resend = useMutation({
    mutationFn: () => resendFirstAdminInvitation(tenantId),
    onSuccess: async (data) => {
      await settle('The invitation was sent again with a new link.')(data.invitation);
      setLink(data.acceptUrl);
    },
  });
  const revoke = useMutation({ mutationFn: () => revokeFirstAdminInvitation(tenantId), onSuccess: settle('The invitation was revoked; its link no longer works.') });
  const invite = useMutation({
    mutationFn: () => inviteFirstAdmin(tenantId, email.trim()),
    onSuccess: async (data) => {
      setEmail('');
      await settle(`An invitation was sent to ${data.invitation.email}.`)(data.invitation);
      setLink(data.acceptUrl);
    },
  });
  const failed = [resend, revoke, invite].find((mutation) => mutation.isError);
  const busy = resend.isPending || revoke.isPending || invite.isPending;
  const { byField } = fieldErrorsFor(invite.error, FIELDS);
  const current = invitation.data ?? null;
  const actions = firstAdminActions(current?.status ?? null);
  // GU-69 part 2: once the first admin has joined, the realm's registration and its console
  const realm = useQuery({
    queryKey: ['enterprise', 'realm-status', tenantId],
    queryFn: ({ signal }) => getEnterpriseRealmStatus(tenantId, signal),
    enabled: actions.accepted,
  });
  const startAction = () => {
    setNotice(null);
    setLink(null);
    resend.reset();
    revoke.reset();
    invite.reset();
  };

  return (
    <Dialog open onClose={busy ? undefined : onClose} fullWidth maxWidth="sm" aria-labelledby="first-admin-title">
      <DialogTitle id="first-admin-title">First admin of {organizationName}</DialogTitle>
      <DialogContent>
        <Stack spacing={2} sx={{ mt: 1 }}>
          {invitation.isLoading && <Typography color="text.secondary">Loading the invitation…</Typography>}
          {invitation.isError && <ErrorPanel error={invitation.error} title="Could not load the invitation" />}
          {invitation.isSuccess && (
            <>
              {current ? (
                <Stack spacing={0.5}>
                  <Typography variant="body2">
                    <strong>{current.email}</strong> · {invitationStatusLabel(current.status)}
                  </Typography>
                  <Typography variant="body2" color="text.secondary">
                    Invited {formatDateTime(current.createdAt)}; the latest link expires {formatDateTime(current.expiresAt)}.
                  </Typography>
                </Stack>
              ) : (
                <Typography variant="body2">The organization has no first-admin invitation.</Typography>
              )}
              {actions.accepted && (
                <Stack spacing={1}>
                  <Typography variant="body2" color="text.secondary">
                    The first admin has joined. The organization&apos;s admins invite everyone else.
                  </Typography>
                  {realm.isError && <ErrorPanel error={realm.error} title="Could not load the realm's status" />}
                  {realm.data && (
                    <>
                      <Typography variant="body2" data-testid="realm-registration">
                        {registrationText(realm.data.registrationClosedAt, formatDateTime)}
                      </Typography>
                      <Typography variant="body2">
                        Next, the first admin connects the company&apos;s identity provider in the realm&apos;s console, signing in
                        there with their account of this organization.
                        {realm.data.consoleUrl && (
                          <>
                            {' '}
                            <Link href={realm.data.consoleUrl} target="_blank" rel="noopener noreferrer">
                              Open the realm&apos;s console
                            </Link>
                          </>
                        )}
                      </Typography>
                    </>
                  )}
                </Stack>
              )}
              {notice && <Alert severity="success">{notice}</Alert>}
              {link && (
                <Stack spacing={1}>
                  <Typography variant="body2">
                    Send this link to the first admin. It is not shown again, and it works only for their email.
                  </Typography>
                  <CopyLinkField url={link} label="First admin's link" />
                </Stack>
              )}
              {actions.invite && (
                <form
                  id="first-admin-invite"
                  onSubmit={(event) => {
                    event.preventDefault();
                    if (email.trim() !== '') {
                      startAction();
                      invite.mutate();
                    }
                  }}
                >
                  <TextField
                    label="First admin's email"
                    size="small"
                    type="email"
                    fullWidth
                    value={email}
                    onChange={(event) => {
                      invite.reset();
                      setEmail(event.target.value);
                    }}
                    error={Boolean(byField.email)}
                    helperText={byField.email ?? 'They get an invitation to sign up in the organization and become its Tenant Admin.'}
                    slotProps={{ htmlInput: { maxLength: EMAIL_MAX } }}
                  />
                </form>
              )}
              {failed && <ErrorPanel error={failed.error} title="That did not work" placedFields={failed === invite ? FIELDS : undefined} />}
            </>
          )}
        </Stack>
      </DialogContent>
      <DialogActions>
        {actions.revoke && (
          <Button
            color="error"
            disabled={busy}
            loading={revoke.isPending}
            onClick={() => {
              startAction();
              revoke.mutate();
            }}
          >
            Revoke
          </Button>
        )}
        {actions.resend && (
          <Button
            disabled={busy}
            loading={resend.isPending}
            onClick={() => {
              startAction();
              resend.mutate();
            }}
          >
            Resend
          </Button>
        )}
        {actions.invite && (
          <Button type="submit" form="first-admin-invite" variant="contained" disabled={busy || email.trim() === ''} loading={invite.isPending}>
            Invite
          </Button>
        )}
        <Button onClick={onClose} disabled={busy}>
          Close
        </Button>
      </DialogActions>
    </Dialog>
  );
}
