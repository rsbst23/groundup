import Button from '@mui/material/Button';
import Paper from '@mui/material/Paper';
import Stack from '@mui/material/Stack';
import Table from '@mui/material/Table';
import TableBody from '@mui/material/TableBody';
import Typography from '@mui/material/Typography';
import { useQuery } from '@tanstack/react-query';
import type { MeDto } from '../../../api/types';
import { ErrorPanel } from '../../../components/ErrorPanel';
import { scopeKey } from '../../scopes/scopeTree';
import { sessionQueryOptions } from '../sessionQuery';
import { useSessionActions } from '../useSessionActions';
import { pathText } from '../pathText';
import { Row } from './sessionRows';

/**
 * Personal settings › Profile (GU-166, design §10): who you are, and where new tabs open (the default scope, GU-112),
 * with Make this my default for the scope this tab is in. The token's details are in the developer tools' Session tab.
 */
export function ProfileDetails({ me }: { me: MeDto }) {
  const { makeDefault } = useSessionActions();
  // The token's own scope, where new tabs open; this tab may be somewhere else
  const defaultScope = useQuery(sessionQueryOptions(null)).data?.scope ?? null;
  const tabScope = me.scope ?? null;
  const isDefault = tabScope !== null && defaultScope !== null && scopeKey(tabScope) === scopeKey(defaultScope);

  return (
    <Paper sx={{ p: 3 }}>
      <Typography variant="h5" component="h1" gutterBottom>
        Profile
      </Typography>
      <Table size="small">
        <TableBody>
          <Row label="Name">{me.displayName ?? '—'}</Row>
          <Row label="Email">{me.email ?? '—'}</Row>
          <Row label="This tab's scope">{tabScope ? pathText(tabScope) : '—'}</Row>
          <Row label="Default scope">
            <Stack direction="row" spacing={2} sx={{ alignItems: 'center' }}>
              <span>{defaultScope ? pathText(defaultScope) : '—'}</span>
              {tabScope && !isDefault && (
                <Button
                  size="small"
                  variant="outlined"
                  loading={makeDefault.isPending}
                  onClick={() => makeDefault.mutate({ levelKey: tabScope.levelKey, scopeId: tabScope.scopeId })}
                >
                  Make this my default
                </Button>
              )}
            </Stack>
          </Row>
        </TableBody>
      </Table>
      {makeDefault.isError && (
        <Stack sx={{ mt: 2 }}>
          <ErrorPanel error={makeDefault.error} title="Could not make it your default" />
        </Stack>
      )}
    </Paper>
  );
}
