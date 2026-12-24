import Button from '@mui/material/Button';
import Chip from '@mui/material/Chip';
import Stack from '@mui/material/Stack';
import Table from '@mui/material/Table';
import TableBody from '@mui/material/TableBody';
import Typography from '@mui/material/Typography';
import { ErrorPanel } from '../../../components/ErrorPanel';
import { formatRemaining } from '../formatRemaining';
import { useSession } from '../sessionQuery';
import { useNow } from '../useNow';
import { useSessionActions } from '../useSessionActions';
import { pathText } from '../pathText';
import { Row, Time } from './sessionRows';

/**
 * The developer tools' Session tab (GU-166, design §10): what /auth/me reports about the session, for testing (the
 * token itself is an HttpOnly cookie the app cannot read), and Refresh token. Signed out, it says so.
 */
export function SessionDetails() {
  const { me, currentTenant } = useSession();
  const { refresh } = useSessionActions();
  const now = useNow(Boolean(me?.expiresAt));
  if (!me) {
    return (
      <Typography color="text.secondary" sx={{ py: 2 }}>
        Not signed in.
      </Typography>
    );
  }
  const remaining = me.expiresAt ? formatRemaining(me.expiresAt, now) : null;
  return (
    <Stack spacing={2} sx={{ py: 2 }}>
      <Table size="small" aria-label="Session">
        <TableBody>
          <Row label="User id">
            <code>{me.userId}</code>
          </Row>
          <Row label="Current tenant">
            {me.tenantId ? (
              <>
                {currentTenant?.name ?? 'Unknown organization'} <code>{me.tenantId}</code>
              </>
            ) : (
              <Typography variant="body2" color="warning.main">
                No current tenant
              </Typography>
            )}
          </Row>
          <Row label="This tab's scope">{me.scope ? pathText(me.scope) : '—'}</Row>
          <Row label="Roles">
            {me.roles.length === 0 ? '—' : me.roles.map((role) => <Chip key={role} size="small" label={role} sx={{ mr: 0.5 }} />)}
          </Row>
          <Row label="Token issued">
            <Time value={me.issuedAt} />
          </Row>
          <Row label="Token expires">
            <Time value={me.expiresAt} /> {me.expiresAt && `(${remaining ? `in ${remaining}` : 'expired'})`}
          </Row>
          {/* When the person last signed in at the identity provider (auth_time), with a password or through their company */}
          <Row label="Signed in at">
            <Time value={me.authTime} />
          </Row>
        </TableBody>
      </Table>
      <Stack direction="row" spacing={2} sx={{ alignItems: 'center' }}>
        <Button variant="outlined" loading={refresh.isPending} onClick={() => refresh.mutate()}>
          Refresh token
        </Button>
        <Typography variant="body2" color="text.secondary">
          Issues a new token for the same session; the sign-in time does not change.
        </Typography>
      </Stack>
      {refresh.isError && <ErrorPanel error={refresh.error} title="Refresh failed" />}
    </Stack>
  );
}
