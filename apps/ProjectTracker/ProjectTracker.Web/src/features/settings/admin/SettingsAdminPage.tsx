import Alert from '@mui/material/Alert';
import Paper from '@mui/material/Paper';
import Tab from '@mui/material/Tab';
import Table from '@mui/material/Table';
import TableBody from '@mui/material/TableBody';
import TableCell from '@mui/material/TableCell';
import TableHead from '@mui/material/TableHead';
import TableRow from '@mui/material/TableRow';
import Tabs from '@mui/material/Tabs';
import Typography from '@mui/material/Typography';
import { useNavigate, useSearch } from '@tanstack/react-router';
import type { DefinitionsListView } from '../../../api/settingsAdmin';
import { RouterLink } from '../../../components/RouterLink';
import { useScopeLevels } from '../../scopes/useScopeLevels';
import { SignedOutPanel } from '../../session/components/SignedOutPanel';
import { useSession } from '../../session/sessionQuery';
import { DefinitionsTab } from './DefinitionsTab';
import { GroupsTab } from './GroupsTab';
import { toAdminTab, toDefinitionsView, toSettingsAdminSearch, type AdminTab } from './settingsAdminSearch';

const ROUTE = '/s/$scope/settings/admin';

/**
 * Settings admin (GU-91, requirement 6): the definitions and groups, and the levels a value can be
 * set at (read-only: the scope levels are registered in code). System Admins only; the API refuses
 * everyone else's changes (ROLE_REQUIRED).
 */
export function SettingsAdminPage() {
  const { me, isLoading } = useSession();
  if (isLoading) {
    return null;
  }
  if (!me) {
    return <SignedOutPanel />;
  }
  if (!me.isSystemAdmin) {
    return (
      <Paper sx={{ p: 3 }}>
        <Typography variant="h5" gutterBottom>
          Settings admin
        </Typography>
        <Alert severity="info">
          System Admin required: only System Admins define settings. The values are on the{' '}
          <RouterLink from={ROUTE} to="/s/$scope/settings">
            Settings
          </RouterLink>{' '}
          page.
        </Alert>
      </Paper>
    );
  }
  return <AdminTabs />;
}

function AdminTabs() {
  const navigate = useNavigate({ from: ROUTE });
  const search = useSearch({ from: ROUTE });
  const tab = toAdminTab(search);
  const view = toDefinitionsView(search);
  const go = (nextTab: AdminTab, next: DefinitionsListView, options?: { replace?: boolean }) =>
    void navigate({ search: toSettingsAdminSearch(nextTab, next), replace: options?.replace ?? false });

  return (
    <Paper sx={{ p: 3 }}>
      <RouterLink from={ROUTE} to="/s/$scope/settings">
        ‹ Settings
      </RouterLink>
      <Typography variant="h5" sx={{ mt: 1 }}>
        Settings admin
      </Typography>
      <Typography color="text.secondary" gutterBottom>
        What can be set, and how it is checked. These apply to every organization; the values are set on the Settings page.
      </Typography>
      <Tabs value={tab} onChange={(_, next: AdminTab) => go(next, { page: 1 })} sx={{ borderBottom: 1, borderColor: 'divider' }}>
        <Tab value="definitions" label="Definitions" />
        <Tab value="groups" label="Groups" />
        <Tab value="levels" label="Levels" />
      </Tabs>
      {tab === 'definitions' && <DefinitionsTab view={view} change={(next, options) => go('definitions', next, options)} />}
      {tab === 'groups' && <GroupsTab view={view} change={(next, options) => go('groups', next, options)} />}
      {tab === 'levels' && <LevelsTable />}
    </Paper>
  );
}

/** The scope levels (GU-105), read-only: an application registers them in code. */
function LevelsTable() {
  const levels = useScopeLevels();
  const name = (id: string | null) => levels.find((l) => l.id === id)?.name ?? '—';
  return (
    <>
      <Typography variant="body2" color="text.secondary" sx={{ my: 2 }}>
        The levels a value can be set at, from the top. The application registers them in code; a setting chooses which of them it allows.
      </Typography>
      <Table size="small" aria-label="Levels">
        <TableHead>
          <TableRow>
            <TableCell>Name</TableCell>
            <TableCell>Key</TableCell>
            <TableCell>Under</TableCell>
            <TableCell>Nesting</TableCell>
            <TableCell>Roles inherited</TableCell>
          </TableRow>
        </TableHead>
        <TableBody>
          {[...levels]
            .sort((a, b) => a.displayOrder - b.displayOrder)
            .map((level) => (
              <TableRow key={level.id}>
                <TableCell>{level.name}</TableCell>
                <TableCell sx={{ fontFamily: 'monospace' }}>{level.key}</TableCell>
                <TableCell>{name(level.parentLevelId)}</TableCell>
                <TableCell>{level.allowsNesting ? 'yes' : 'no'}</TableCell>
                <TableCell>{level.inheritsRoles ? 'yes' : 'no'}</TableCell>
              </TableRow>
            ))}
        </TableBody>
      </Table>
    </>
  );
}
