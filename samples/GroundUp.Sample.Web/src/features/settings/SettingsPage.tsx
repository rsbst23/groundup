import Chip from '@mui/material/Chip';
import MenuItem from '@mui/material/MenuItem';
import Paper from '@mui/material/Paper';
import Stack from '@mui/material/Stack';
import TextField from '@mui/material/TextField';
import Typography from '@mui/material/Typography';
import { useQuery } from '@tanstack/react-query';
import { useNavigate, useSearch } from '@tanstack/react-router';
import type { ResolvedSettingDto } from '../../api/types';
import { ErrorPanel } from '../../components/ErrorPanel';
import { RouterLink } from '../../components/RouterLink';
import { ListTable, type ListColumn } from '../list/ListTable';
import { usePageBack } from '../list/useListView';
import { SignedOutPanel } from '../session/components/SignedOutPanel';
import { useSession } from '../session/sessionQuery';
import { SettingValue } from './SettingValue';
import { sourceText } from './settingDisplay';
import { settingGroupsQueryOptions, settingsPageQueryOptions } from './settingsQuery';
import { toSettingsSearch, toSettingsView } from './settingsSearch';

const ROUTE = '/s/$scope/settings/';

/**
 * The settings at the tab's scope (GU-91, mockup 1): the value that applies here and where it comes
 * from, by group; a setting opens its page. The API checks the read rights (a "read below" right held
 * above counts), so a refusal is shown as it comes.
 */
export function SettingsPage() {
  const { me, isLoading } = useSession();
  if (isLoading) {
    return null;
  }
  return me ? <SettingsTable scopeName={me.scope?.name ?? 'this scope'} /> : <SignedOutPanel />;
}

function SettingsTable({ scopeName }: { scopeName: string }) {
  const navigate = useNavigate({ from: ROUTE });
  const search = useSearch({ from: ROUTE });
  const view = toSettingsView(search);
  const change = (next: typeof view, options?: { replace?: boolean }) =>
    void navigate({ search: toSettingsSearch(next), replace: options?.replace ?? false });
  const settings = useQuery(settingsPageQueryOptions(view));
  const groups = useQuery(settingGroupsQueryOptions);
  usePageBack(settings.data, settings.isPlaceholderData, { state: view, change: (state, options) => change({ ...view, ...state }, options) });
  const groupName = (row: ResolvedSettingDto) => groups.data?.find((g) => g.id === row.definition.groupId)?.displayName ?? '';

  const columns: ListColumn<ResolvedSettingDto>[] = [
    {
      label: 'Name',
      sortField: 'name',
      render: (row) => (
        <Stack>
          <RouterLink
            from={ROUTE}
            to="/s/$scope/settings/$key"
            params={(prev) => ({ ...prev, key: row.definition.key })}
          >
            {row.definition.displayName}
          </RouterLink>
          <Typography variant="caption" color="text.secondary">
            {row.definition.key}
          </Typography>
        </Stack>
      ),
    },
    {
      label: 'Value here',
      render: (row) => (
        <Stack direction="row" spacing={1} sx={{ alignItems: 'center' }}>
          <SettingValue definition={row.definition} value={row.effectiveValue} />
          {row.definition.isReadOnly && (
            <Typography variant="caption" color="text.secondary">
              read-only
            </Typography>
          )}
        </Stack>
      ),
    },
    {
      label: 'From',
      render: (row) => {
        const source = sourceText(row);
        return source.kind === 'here' ? (
          <Chip size="small" color="primary" variant="outlined" label="here" />
        ) : (
          <Typography variant="body2" color={source.kind === 'default' ? 'text.secondary' : 'text.primary'}>
            {source.text}
          </Typography>
        );
      },
    },
    { label: 'Group', sortField: 'group', render: groupName },
  ];

  return (
    <Paper sx={{ p: 3 }}>
      <Typography variant="h5">Settings at {scopeName}</Typography>
      <Typography color="text.secondary" gutterBottom>
        The value that applies here, and where it comes from. Open a setting to see it at every level and change it.
      </Typography>
      {settings.isError ? (
        <ErrorPanel error={settings.error} title="Could not load the settings" />
      ) : (
        <ListTable
          columns={columns}
          rows={settings.data?.items}
          rowKey={(row) => row.definition.id}
          totalRecords={settings.data?.totalRecords ?? 0}
          state={view}
          onChange={(state, options) => change({ ...view, ...state }, options)}
          searchLabel="Search name or key"
          filters={
            <TextField
              select
              size="small"
              label="Group"
              value={view.group ?? ''}
              onChange={(event) => change({ ...view, group: event.target.value || undefined, page: 1 })}
              sx={{ minWidth: 200 }}
            >
              <MenuItem value="">All</MenuItem>
              {(groups.data ?? []).map((g) => (
                <MenuItem key={g.id} value={g.key}>
                  {g.displayName}
                </MenuItem>
              ))}
            </TextField>
          }
          emptyText="No settings."
        />
      )}
    </Paper>
  );
}